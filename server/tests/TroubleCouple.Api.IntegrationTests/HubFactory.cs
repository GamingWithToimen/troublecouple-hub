using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using TroubleCouple.Api.IntegrationTests.Auth;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Integrations.Discord;
using TroubleCouple.Integrations.Twitch;

namespace TroubleCouple.Api.IntegrationTests;

/// <summary>The API wired to a real database, with a controllable clock.</summary>
/// <param name="settings">Extra configuration for one test class (for example a small upload limit).</param>
public sealed class HubFactory(string connectionString, IReadOnlyDictionary<string, string>? settings = null) : WebApplicationFactory<Program>
{
    /// <summary>A fixed test key for the Data Protection key ring: 32 readable bytes, base64-encoded at runtime. Not a secret.</summary>
    public static readonly string TestKeyEncryptionKey = Convert.ToBase64String("test-key-for-integration-tests!!"u8.ToArray());

    /// <summary>The Twitch user id allowed to sign in during tests (Bootstrap__OwnerTwitchUserId).</summary>
    public const string OwnerTwitchUserId = "1000001";

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 11, 28, 13, 50, 0, TimeSpan.Zero));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", connectionString);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("DataProtection:KeyEncryptionKey", TestKeyEncryptionKey);
        builder.UseSetting("Bootstrap:OwnerTwitchUserId", OwnerTwitchUserId);
        builder.UseSetting("Twitch:ClientId", "test-client-id");
        builder.UseSetting("Twitch:ClientSecret", "test-client-secret");
        builder.UseSetting("Discord:ClientId", "1111");
        builder.UseSetting("Discord:ClientSecret", "test-discord-secret");
        builder.UseSetting("Discord:BotToken", "test-bot");
        builder.UseSetting("Discord:RedirectUri", "http://localhost/api/integrations/discord/callback");
        // Tests run the outbox by hand (OutboxProcessor.RunOnceAsync) so timing is under their control.
        builder.UseSetting("Outbox:Enabled", "false");
        builder.UseSetting("Jobs:Enabled", "false");
        builder.UseSetting("Media:Root", MediaRoot);
        foreach (var (key, value) in settings ?? new Dictionary<string, string>())
        {
            builder.UseSetting(key, value);
        }
        builder.ConfigureServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(Clock));
            // "Back from Twitch" is simulated: the external scheme reads test headers instead of a real OAuth callback.
            services.PostConfigure<AuthenticationOptions>(o => o.SchemeMap["tc_external"].HandlerType = typeof(FakeTwitchExternalHandler));
            // Twitch itself is a stub: no test ever calls the real api.twitch.tv.
            services.AddHttpClient<ITwitchApi, TwitchApi>().ConfigurePrimaryHttpMessageHandler(() => Twitch);
            services.AddHttpClient(TwitchTokenStore.IdentityClient).ConfigurePrimaryHttpMessageHandler(() => Twitch);
            // Discord (discord.com/api/v10) answers from the same stub; routes include the host.
            services.AddHttpClient<IDiscordApi, DiscordApi>().ConfigurePrimaryHttpMessageHandler(() => Twitch);
            services.Replace(ServiceDescriptor.Singleton<IDiscordGateway>(DiscordGateway));
            ExtraServices?.Invoke(services);
        });
    }

    /// <summary>Extra services for one test (for example a startup filter that sets the client IP).</summary>
    public Action<IServiceCollection>? ExtraServices { get; init; }

    /// <summary>Where this test host stores uploaded clips (D31); a fresh folder per host.</summary>
    public string MediaRoot { get; } = Path.Combine(Path.GetTempPath(), $"tc-media-{Guid.NewGuid():N}");

    /// <summary>The Discord gateway for this test host; tests raise events on it.</summary>
    public Discord.FakeDiscordGateway DiscordGateway { get; } = new();

    /// <summary>The stubbed Twitch (api.twitch.tv and id.twitch.tv) for this test host.</summary>
    public TwitchHttpStub Twitch { get; } = new();

    /// <summary>A browser-like client that has signed in with the channel account (through the simulated Twitch return).</summary>
    public async Task<HttpClient> CreateSignedInClientAsync()
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/complete");
        request.Headers.Add(FakeTwitchExternalHandler.TwitchIdHeader, OwnerTwitchUserId);
        using var response = await client.SendAsync(request);

        // Like the SPA: read the antiforgery token from the session call and send it on every request.
        using var session = await client.GetAsync(new Uri("/api/auth/session", UriKind.Relative));
        if (session.Headers.TryGetValues("Set-Cookie", out var cookies)
            && cookies.FirstOrDefault(c => c.StartsWith("XSRF-TOKEN=", StringComparison.Ordinal)) is { } xsrf)
        {
            client.DefaultRequestHeaders.Add("X-XSRF-TOKEN", Uri.UnescapeDataString(xsrf.Split(';')[0]["XSRF-TOKEN=".Length..]));
        }

        return client;
    }

    /// <summary>
    /// A client signed in as a moderator with no areas (review M11): the channel account signs in once, is made a moderator,
    /// and signs in again, so the cookie carries a moderator's permissions. Dispose the returned scope to make it the owner again.
    /// </summary>
    public async Task<(HttpClient Client, IAsyncDisposable Restore)> CreateModeratorClientAsync()
    {
        using (await CreateSignedInClientAsync())
        {
        }

        await SetOwnerRoleAsync("moderator");
        return (await CreateSignedInClientAsync(), new RestoreOwner(this));
    }

    private async Task SetOwnerRoleAsync(string role)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TroubleCouple.Infrastructure.Persistence.AppDbContext>();
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE users SET team_role = {role}");
    }

    private sealed class RestoreOwner(HubFactory factory) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await factory.SetOwnerRoleAsync("owner");
    }
}
