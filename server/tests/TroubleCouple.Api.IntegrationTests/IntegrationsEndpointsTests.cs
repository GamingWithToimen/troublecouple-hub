using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Application.Integrations;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public sealed class IntegrationsEndpointsTests(PostgresFixture db) : IAsyncLifetime
{
    private const string Validate = "GET id.twitch.tv/oauth2/validate";
    private HubFactory _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await Db(c => c.Database.ExecuteSqlRawAsync(
            "TRUNCATE outbox_messages, streams, categories, audit_log, integrations, notification_preferences, user_preferences, user_roles, user_logins, users CASCADE"));
        _client = await _factory.CreateSignedInClientAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task<Integration> Twitch() => Db(c => c.Integrations.AsNoTracking().SingleAsync(i => i.Provider == Providers.Twitch));

    private const string ValidJson = """{"client_id":"test-client-id","login":"troublecouple2418","scopes":["channel:manage:schedule"],"user_id":"1000001","expires_in":13000}""";

    [Fact]
    public async Task Sync_now_checks_the_token_and_records_the_time()
    {
        _factory.Twitch.On(Validate, HttpStatusCode.OK, ValidJson);

        var response = await _client.PostAsync(new Uri("/api/integrations/twitch/sync", UriKind.Relative), null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var card = (await response.Content.ReadFromJsonAsync<JsonElement>())!;
        card.GetProperty("state").GetString().ShouldBe("connected");
        card.GetProperty("lastSyncAt").GetDateTimeOffset().ShouldBe(_factory.Clock.GetUtcNow());
    }

    [Fact]
    public async Task An_expired_token_is_refreshed_during_the_check()
    {
        _factory.Twitch.On(Validate, HttpStatusCode.Unauthorized).On(Validate, HttpStatusCode.OK, ValidJson);
        _factory.Twitch.On("POST id.twitch.tv/oauth2/token", HttpStatusCode.OK, """{"access_token":"fresh","refresh_token":"fresh-r","expires_in":14400}""");

        await _client.PostAsync(new Uri("/api/integrations/twitch/sync", UriKind.Relative), null);

        (await Twitch()).State.ShouldBe(IntegrationStates.Connected);
        _factory.Twitch.Calls.Count(c => c.Route == "POST id.twitch.tv/oauth2/token").ShouldBe(1);
    }

    [Fact]
    public async Task A_token_that_cannot_be_refreshed_turns_the_card_amber()
    {
        _factory.Twitch.On(Validate, HttpStatusCode.Unauthorized);
        _factory.Twitch.On("POST id.twitch.tv/oauth2/token", HttpStatusCode.BadRequest, """{"message":"Invalid refresh token"}""");

        var card = (await (await _client.PostAsync(new Uri("/api/integrations/twitch/sync", UriKind.Relative), null)).Content.ReadFromJsonAsync<JsonElement>())!;

        card.GetProperty("state").GetString().ShouldBe("error");
        card.GetProperty("lastErrorMessage").GetString().ShouldBe("Twitch sign-in expired");
    }

    [Fact]
    public async Task Disconnect_is_immediate_and_revocation_waits_for_undo()
    {
        (await _client.DeleteAsync(new Uri("/api/integrations/twitch", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var twitch = await Twitch();
        twitch.State.ShouldBe(IntegrationStates.Disconnected);
        twitch.AccessTokenProtected.ShouldNotBeNull();
        var revoke = (await Db(c => c.OutboxMessages.AsNoTracking().ToListAsync())).ShouldHaveSingleItem();
        revoke.Type.ShouldBe(TwitchConnection.RevokeType);
        revoke.NextAttemptAt.ShouldBe(_factory.Clock.GetUtcNow().AddSeconds(7));
        (await Db(c => c.AuditLog.AsNoTracking().Select(a => a.Action).ToListAsync())).ShouldContain("integration.disconnected");
    }

    [Fact]
    public async Task Restore_within_the_window_cancels_revocation()
    {
        await _client.DeleteAsync(new Uri("/api/integrations/twitch", UriKind.Relative));

        var restored = await _client.PostAsync(new Uri("/api/integrations/twitch/restore", UriKind.Relative), null);

        restored.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Twitch()).State.ShouldBe(IntegrationStates.Connected);
        (await Db(c => c.OutboxMessages.AsNoTracking().CountAsync())).ShouldBe(0);
    }

    [Fact]
    public async Task Restore_after_revocation_asks_to_connect_again()
    {
        await _client.DeleteAsync(new Uri("/api/integrations/twitch", UriKind.Relative));
        await Db(async c =>
        {
            await c.OutboxMessages.ExecuteDeleteAsync();
            (await c.Integrations.SingleAsync(i => i.Provider == Providers.Twitch)).ClearTokens();
            return await c.SaveChangesAsync();
        });

        var restored = await _client.PostAsync(new Uri("/api/integrations/twitch/restore", UriKind.Relative), null);

        restored.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Connect_starts_the_twitch_flow_and_returns_to_settings()
    {
        using var client = _factory.CreateClient(new() { AllowAutoRedirect = false });
        var signedIn = await _factory.CreateSignedInClientAsync();

        var response = await signedIn.GetAsync(new Uri("/api/integrations/twitch/connect", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.ShouldBe("/api/auth/login/twitch?returnUrl=%2Fsettings%2Fintegrations");
    }
}
