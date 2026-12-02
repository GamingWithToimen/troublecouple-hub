using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Live;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Live;

[Collection(DatabaseCollection.Name)]
public sealed class RealtimeTests(PostgresFixture db) : IAsyncLifetime
{
    private HubFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.ExecuteSqlRawAsync(
            "TRUNCATE audit_log, integrations, notification_preferences, user_preferences, user_roles, user_logins, users CASCADE");
        _factory.Services.GetRequiredService<LiveTracker>().SetOffline();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    /// <summary>Signs in like a browser and returns the session cookie for the SignalR connection.</summary>
    private async Task<string> SessionCookie()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/complete");
        request.Headers.Add(Auth.FakeTwitchExternalHandler.TwitchIdHeader, HubFactory.OwnerTwitchUserId);
        using var response = await client.SendAsync(request);
        return response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("tc_session=", StringComparison.Ordinal)).Split(';')[0];
    }

    private HubConnection Connect(string? cookie) =>
        new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, "/hubs/live"), o =>
            {
                o.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                if (cookie is not null)
                {
                    o.Headers["Cookie"] = cookie;
                }
            })
            .Build();

    [Fact]
    public async Task A_stored_notification_reaches_the_browser_only_after_the_commit()
    {
        await using var connection = Connect(await SessionCookie());
        var heard = new TaskCompletionSource();
        connection.On("notification", () => heard.TrySetResult());
        await connection.StartAsync();

        await using var scope = _factory.Services.CreateAsyncScope();
        var ctx = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await ctx.Database.BeginTransactionAsync();
        await TroubleCouple.Application.Notifications.NotificationService.RaiseAsync(
            ctx, _factory.Clock.GetUtcNow(), new("new_follower", "heart", [new("Viewer9", true)], "/community", null), CancellationToken.None);
        await ctx.SaveChangesAsync();
        await Task.Delay(300);
        heard.Task.IsCompleted.ShouldBeFalse();

        await transaction.CommitAsync();
        await heard.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task A_signed_in_browser_hears_about_live_changes()
    {
        await using var connection = Connect(await SessionCookie());
        var status = new TaskCompletionSource();
        var stats = new TaskCompletionSource<JsonElement>();
        connection.On("liveStatusChanged", () => status.TrySetResult());
        connection.On<JsonElement>("liveStats", s => stats.TrySetResult(s));
        await connection.StartAsync();

        var notifier = _factory.Services.GetRequiredService<ILiveNotifier>();
        await notifier.LiveStatusChangedAsync(CancellationToken.None);
        await notifier.LiveStatsAsync(new LiveState(Guid.NewGuid(), "1", DateTimeOffset.UtcNow, "Live", null, "Lethal Company", 236, 12), 48, CancellationToken.None);

        await status.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var payload = await stats.Task.WaitAsync(TimeSpan.FromSeconds(10));
        payload.GetProperty("viewers").GetInt32().ShouldBe(236);
        payload.GetProperty("chatPerMinute").GetInt32().ShouldBe(48);
        payload.GetProperty("followsThisStream").GetInt32().ShouldBe(12);
    }

    [Fact]
    public async Task Without_a_session_the_hub_refuses_the_connection()
    {
        await using var connection = Connect(cookie: null);

        var error = await Should.ThrowAsync<HttpRequestException>(() => connection.StartAsync());
        error.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_console_starts_from_the_current_live_state()
    {
        using var client = await _factory.CreateSignedInClientAsync();
        (await client.GetFromJsonAsync<JsonElement>(new Uri("/api/live", UriKind.Relative))).GetProperty("live").GetBoolean().ShouldBeFalse();

        _factory.Services.GetRequiredService<LiveTracker>().SetLive(new LiveState(Guid.NewGuid(), "1", new DateTimeOffset(2026, 11, 28, 13, 38, 0, TimeSpan.Zero), "Lethal with chat", null, "Lethal Company", 236, 12));
        var live = await client.GetFromJsonAsync<JsonElement>(new Uri("/api/live", UriKind.Relative));

        live.GetProperty("live").GetBoolean().ShouldBeTrue();
        live.GetProperty("viewers").GetInt32().ShouldBe(236);
        live.GetProperty("categoryName").GetString().ShouldBe("Lethal Company");
    }
}
