using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Twitch;

[Collection(DatabaseCollection.Name)]
public sealed class TwitchTokenStoreTests(PostgresFixture db) : IAsyncLifetime
{
    private HubFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.ExecuteSqlRawAsync(
                "TRUNCATE audit_log, integrations, notification_preferences, user_preferences, user_roles, user_logins, users CASCADE");
        }

        // Signing in stores the broadcaster token (real-access-token / real-refresh-token from the fake Twitch return).
        (await _factory.CreateSignedInClientAsync()).Dispose();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private async Task<T> WithScope<T>(Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider);
    }

    private Task<Integration> TwitchRow() =>
        WithScope(sp => sp.GetRequiredService<AppDbContext>().Integrations.AsNoTracking().SingleAsync(i => i.Provider == Providers.Twitch));

    [Fact]
    public async Task Credentials_are_decrypted_for_the_call()
    {
        var credentials = await WithScope(sp => sp.GetRequiredService<ITwitchTokens>().GetAsync(CancellationToken.None));

        credentials.ShouldBe(new TwitchCredentials(HubFactory.OwnerTwitchUserId, "real-access-token"));
    }

    [Fact]
    public async Task Refresh_stores_the_new_tokens_encrypted()
    {
        _factory.Twitch.On("POST id.twitch.tv/oauth2/token", HttpStatusCode.OK, """{"access_token":"fresh-access","refresh_token":"fresh-refresh","expires_in":14400}""");

        var credentials = await WithScope(sp => sp.GetRequiredService<ITwitchTokens>().RefreshAsync(CancellationToken.None));

        credentials.AccessToken.ShouldBe("fresh-access");
        var sent = _factory.Twitch.Calls.ShouldHaveSingleItem().Body!;
        sent.ShouldContain("grant_type=refresh_token");
        sent.ShouldContain("refresh_token=real-refresh-token");
        var row = await TwitchRow();
        row.AccessTokenProtected!.ShouldNotContain("fresh-access");
        row.TokenExpiresAt.ShouldBe(_factory.Clock.GetUtcNow().AddHours(4));
        (await WithScope(sp => sp.GetRequiredService<ITwitchTokens>().GetAsync(CancellationToken.None))).AccessToken.ShouldBe("fresh-access");
    }

    [Fact]
    public async Task A_refused_refresh_puts_the_integration_in_error()
    {
        _factory.Twitch.On("POST id.twitch.tv/oauth2/token", HttpStatusCode.BadRequest, """{"status":400,"message":"Invalid refresh token"}""");

        await Should.ThrowAsync<TwitchNotConnectedException>(() => WithScope(sp => sp.GetRequiredService<ITwitchTokens>().RefreshAsync(CancellationToken.None)));

        var row = await TwitchRow();
        row.State.ShouldBe(IntegrationStates.Error);
        row.LastErrorMessage.ShouldBe("Twitch sign-in expired");
        (await Should.ThrowAsync<TwitchNotConnectedException>(() => WithScope(sp => sp.GetRequiredService<ITwitchTokens>().GetAsync(CancellationToken.None))))
            .Message.ShouldBe("Twitch sign-in expired");
    }
}
