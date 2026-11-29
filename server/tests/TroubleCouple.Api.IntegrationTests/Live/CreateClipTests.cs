using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Application.Live;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Live;

/// <summary>Decision D29: "Clip it" in the live console asks Twitch to clip the last 30 seconds.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class CreateClipTests(PostgresFixture db) : IAsyncLifetime
{
    private const string CreateClip = "POST api.twitch.tv/helix/clips";
    private HubFactory _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await Db(c => c.Database.ExecuteSqlRawAsync(
            "TRUNCATE clips, outbox_messages, streams, categories, audit_log, integrations, notification_preferences, user_preferences, user_roles, user_logins, users CASCADE"));
        _client = await _factory.CreateSignedInClientAsync();
        await Db(c => c.Database.ExecuteSqlRawAsync("UPDATE integrations SET scopes = array_append(array_remove(scopes, 'clips:edit'), 'clips:edit')"));
        Tracker.SetOffline();
    }

    public async Task DisposeAsync()
    {
        Tracker.SetOffline();
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private LiveTracker Tracker => _factory.Services.GetRequiredService<LiveTracker>();

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private void GoLive() =>
        Tracker.SetLive(new LiveState(Guid.NewGuid(), "40000011", _factory.Clock.GetUtcNow().AddMinutes(-30), "Lethal with chat", null, "Lethal Company", 120, 3));

    private Task<HttpResponseMessage> Clip() => _client.PostAsync(new Uri("/api/live/clip", UriKind.Relative), null);

    private static async Task<JsonElement> Json(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>())!;

    [Fact]
    public async Task Clipping_while_live_returns_the_edit_link()
    {
        GoLive();
        _factory.Twitch.On(CreateClip, HttpStatusCode.Accepted, """{"data":[{"id":"FiveWordsForClipSlug","edit_url":"https://clips.twitch.tv/FiveWordsForClipSlug/edit"}]}""");

        var response = await Clip();

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var clip = await Json(response);
        clip.GetProperty("id").GetString().ShouldBe("FiveWordsForClipSlug");
        clip.GetProperty("editUrl").GetString().ShouldBe("https://clips.twitch.tv/FiveWordsForClipSlug/edit");
        _factory.Twitch.Calls.Single(c => c.Route == CreateClip).Query.ShouldBe($"?broadcaster_id={HubFactory.OwnerTwitchUserId}");
    }

    [Fact]
    public async Task Clipping_while_offline_is_refused()
    {
        var response = await Clip();

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Json(response)).GetProperty("title").GetString().ShouldBe("You can only clip while you are live.");
        _factory.Twitch.Calls.ShouldNotContain(c => c.Route == CreateClip);
    }

    [Fact]
    public async Task Without_the_clip_permission_it_asks_to_sign_in_again()
    {
        GoLive();
        await Db(c => c.Database.ExecuteSqlRawAsync("UPDATE integrations SET scopes = array_remove(scopes, 'clips:edit')"));

        var response = await Clip();

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Json(response)).GetProperty("title").GetString().ShouldBe("Twitch needs one more permission to make clips. Sign out and sign in again with Twitch.");
        _factory.Twitch.Calls.ShouldNotContain(c => c.Route == CreateClip);
    }

    [Fact]
    public async Task A_clip_twitch_refuses_says_why()
    {
        GoLive();
        _factory.Twitch.On(CreateClip, HttpStatusCode.Forbidden, """{"error":"Forbidden","status":403,"message":"Clips are disabled for this channel."}""");

        var response = await Clip();

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Json(response)).GetProperty("title").GetString().ShouldBe("Twitch did not make the clip: Clips are disabled for this channel.");
    }
}
