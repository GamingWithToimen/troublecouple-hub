using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Domain.Clips;
using TroubleCouple.Domain.Outbox;
using TroubleCouple.Infrastructure.Outbox;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Clips;

[Collection(DatabaseCollection.Name)]
public sealed class ClipsEndpointsTests(PostgresFixture db) : IAsyncLifetime
{
    private const string ClipsRoute = "GET api.twitch.tv/helix/clips";
    private const string DeleteVideos = "DELETE api.twitch.tv/helix/videos";
    private HubFactory _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await Db(c => c.Database.ExecuteSqlRawAsync(
            "TRUNCATE clips, outbox_messages, streams, categories, audit_log, integrations, notification_preferences, user_preferences, user_roles, user_logins, users CASCADE"));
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

    private static async Task<JsonElement> Json(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>())!;

    private Task<JsonElement> Get(string query) => _client.GetFromJsonAsync<JsonElement>(new Uri($"/api/clips{query}", UriKind.Relative));

    private Task<HttpResponseMessage> Patch(Guid id, string status) => _client.PatchAsJsonAsync($"/api/clips/{id}", new { status });

    /// <summary>Clock is 28 Nov 13:50 UTC. Five items: three clips, a highlight and an archived clip.</summary>
    private Task<Dictionary<string, Guid>> SeedAsync() => Db(async c =>
    {
        var now = _factory.Clock.GetUtcNow();
        Clip Make(string kind, string id, string title, string game, string by, int hoursAgo, int views, int first24h)
        {
            var clip = Clip.FromTwitch(kind, id, title, null, game, by, now.AddHours(-hoursAgo), 30, first24h, $"https://t/{id}.jpg", $"https://clips.twitch.tv/{id}",
                kind == ClipKinds.Highlight ? id : null, null, now.AddHours(-hoursAgo + 1));
            clip.ApplySync(title, views, clip.ThumbnailUrl, null, game, now);
            return clip;
        }

        var all = new[]
        {
            Make(ClipKinds.Clip, "quota", "Quota or divorce", "Lethal Company", "pixelpanda_", 30, 900, 120),
            Make(ClipKinds.Clip, "ghost", "The ghost was RIGHT there", "Phasmophobia", "BramBraadworst", 5, 300, 300),
            Make(ClipKinds.Clip, "jump", "Jump scare compilation", "Lethal Company", "nightowl", 50, 1500, 40),
            Make(ClipKinds.Highlight, "777", "Best of November", "Lethal Company", "TroubleCouple", 60, 80, 10),
            Make(ClipKinds.Clip, "old", "Old archived clip", "Minecraft", "pixelpanda_", 80, 5000, 5000),
        };
        all[0].SetStatus(ClipStatuses.Published);
        all[2].SetStatus(ClipStatuses.Draft);
        all[3].SetStatus(ClipStatuses.Published);
        all[4].SetStatus(ClipStatuses.Archived);
        c.Clips.AddRange(all);
        await c.SaveChangesAsync();
        return all.ToDictionary(x => x.TwitchId, x => x.Id);
    });

    private static List<string> Titles(JsonElement page) => [.. page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("title").GetString()!)];

    [Fact]
    public async Task List_filters_searches_sorts_and_counts()
    {
        await SeedAsync();

        var all = await Get("");
        Titles(all).ShouldBe(["The ghost was RIGHT there", "Quota or divorce", "Jump scare compilation", "Best of November"]);
        all.GetProperty("total").GetInt32().ShouldBe(4);
        all.GetProperty("matching").GetInt32().ShouldBe(4);
        var facets = all.GetProperty("facets");
        facets.GetProperty("all").GetInt32().ShouldBe(4);
        facets.GetProperty("clips").GetInt32().ShouldBe(3);
        facets.GetProperty("highlights").GetInt32().ShouldBe(1);
        facets.GetProperty("totalViews").GetInt64().ShouldBe(2780);
        facets.GetProperty("games").EnumerateArray().Select(g => g.GetString()).ShouldBe(["Lethal Company", "Phasmophobia"]);

        Titles(await Get("?q=bram")).ShouldBe(["The ghost was RIGHT there"]); // creator
        Titles(await Get("?q=lethal&type=clip")).ShouldBe(["Quota or divorce", "Jump scare compilation"]); // game
        Titles(await Get("?game=Phasmophobia")).ShouldBe(["The ghost was RIGHT there"]);
        Titles(await Get("?status=draft")).ShouldBe(["Jump scare compilation"]);
        Titles(await Get("?sort=views")).ShouldBe(["Jump scare compilation", "Quota or divorce", "The ghost was RIGHT there", "Best of November"]);
        Titles(await Get("?sort=fast")).ShouldBe(["The ghost was RIGHT there", "Quota or divorce", "Jump scare compilation", "Best of November"]);
        var filtered = await Get("?type=highlight");
        filtered.GetProperty("matching").GetInt32().ShouldBe(1);
        filtered.GetProperty("facets").GetProperty("all").GetInt32().ShouldBe(4);
    }

    [Fact]
    public async Task Archived_items_only_show_when_asked_for()
    {
        await SeedAsync();

        Titles(await Get("?status=archived")).ShouldBe(["Old archived clip"]);
        Titles(await Get("?q=archived")).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("?sort=likes", "sort")]
    [InlineData("?status=deleted", "status")]
    [InlineData("?type=vod", "type")]
    public async Task Unknown_filter_values_are_rejected_with_the_field(string query, string field)
    {
        var response = await _client.GetAsync(new Uri($"/api/clips{query}", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Json(response)).GetProperty("errors").TryGetProperty(field, out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Processing_cannot_be_set()
    {
        var ids = await SeedAsync();

        var response = await Patch(ids["quota"], "processing");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Json(response)).GetProperty("errors").GetProperty("status")[0].GetString().ShouldBe("Choose Published, Draft or Archived");
    }

    [Fact]
    public async Task Archiving_a_clip_never_calls_twitch()
    {
        var ids = await SeedAsync();

        var clip = await Json(await Patch(ids["quota"], "archived"));

        clip.GetProperty("status").GetString().ShouldBe("archived");
        (await Db(c => c.OutboxMessages.CountAsync())).ShouldBe(0);
    }

    [Fact]
    public async Task Archiving_a_highlight_deletes_it_on_twitch_after_the_undo_window()
    {
        var ids = await SeedAsync();
        _factory.Twitch.On(DeleteVideos, HttpStatusCode.OK, """{"data":["777"]}""");

        (await Patch(ids["777"], "archived")).StatusCode.ShouldBe(HttpStatusCode.OK);
        var message = await Db(c => c.OutboxMessages.AsNoTracking().SingleAsync());
        message.Type.ShouldBe("twitch.video.delete");
        message.NextAttemptAt.ShouldBe(_factory.Clock.GetUtcNow().AddSeconds(7));

        await _factory.Services.GetRequiredService<OutboxProcessor>().RunOnceAsync(CancellationToken.None);
        _factory.Twitch.Calls.ShouldNotContain(c => c.Route == DeleteVideos); // still inside the window

        _factory.Clock.Advance(TimeSpan.FromSeconds(8));
        await _factory.Services.GetRequiredService<OutboxProcessor>().RunOnceAsync(CancellationToken.None);
        _factory.Twitch.Calls.Single(c => c.Route == DeleteVideos).Query.ShouldBe("?id=777");
        (await Db(c => c.OutboxMessages.AsNoTracking().SingleAsync())).Status.ShouldBe(OutboxStatuses.Succeeded);
    }

    [Fact]
    public async Task Undo_within_the_window_keeps_the_highlight_on_twitch()
    {
        var ids = await SeedAsync();
        await Patch(ids["777"], "archived");

        var restored = await Json(await Patch(ids["777"], "published"));

        restored.GetProperty("status").GetString().ShouldBe("published");
        (await Db(c => c.OutboxMessages.CountAsync())).ShouldBe(0);
        _factory.Clock.Advance(TimeSpan.FromSeconds(8));
        await _factory.Services.GetRequiredService<OutboxProcessor>().RunOnceAsync(CancellationToken.None);
        _factory.Twitch.Calls.ShouldNotContain(c => c.Route == DeleteVideos);
    }

    [Fact]
    public async Task To_review_counts_processing_and_draft()
    {
        await SeedAsync();

        (await Get("/to-review")).GetProperty("count").GetInt32().ShouldBe(2); // "ghost" is processing, "jump" is draft
    }

    [Fact]
    public async Task One_clip_opens_by_id()
    {
        var ids = await SeedAsync();

        var clip = await Get($"/{ids["ghost"]}");

        clip.GetProperty("kind").GetString().ShouldBe("clip");
        clip.GetProperty("creatorName").GetString().ShouldBe("BramBraadworst");
        clip.GetProperty("viewsFirst24h").GetInt32().ShouldBe(300);
        clip.GetProperty("url").GetString().ShouldBe("https://clips.twitch.tv/ghost");
        (await _client.GetAsync(new Uri($"/api/clips/{Guid.NewGuid()}", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Sync_from_twitch_reports_what_arrived()
    {
        _factory.Twitch.On(ClipsRoute, HttpStatusCode.OK, """{"data":[{"id":"new1","url":"https://clips.twitch.tv/new1","creator_name":"pixelpanda_","video_id":"","game_id":"","title":"Fresh","view_count":2,"created_at":"2026-11-28T13:00:00Z","thumbnail_url":"https://t/new1.jpg","duration":12.0}],"pagination":{}}""")
            .On("GET api.twitch.tv/helix/videos", HttpStatusCode.OK, """{"data":[],"pagination":{}}""");

        var result = await Json(await _client.PostAsync(new Uri("/api/clips/sync", UriKind.Relative), null));

        result.GetProperty("added").GetInt32().ShouldBe(1);
        (await Get("/to-review")).GetProperty("count").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Sync_explains_when_twitch_is_unreachable()
    {
        // A refused request takes the same path as an outage; 5xx would be retried by the resilience handler on the
        // test host's frozen clock, so it is not used here.
        _factory.Twitch.On(ClipsRoute, HttpStatusCode.BadRequest, """{"message":"upstream"}""");

        var response = await _client.PostAsync(new Uri("/api/clips/sync", UriKind.Relative), null);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Json(response)).GetProperty("title").GetString().ShouldBe("Twitch did not answer. Try again in a moment.");
        (await Db(c => c.Clips.CountAsync())).ShouldBe(0);
    }

    [Fact]
    public async Task Sync_explains_when_twitch_is_not_connected()
    {
        await Db(c => c.Database.ExecuteSqlRawAsync("UPDATE integrations SET state = 'disconnected'"));

        var response = await _client.PostAsync(new Uri("/api/clips/sync", UriKind.Relative), null);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Json(response)).GetProperty("title").GetString().ShouldBe("Twitch is not connected. Reconnect it in Settings to sync clips.");
    }

    [Fact]
    public async Task Clips_need_a_session()
    {
        using var anonymous = _factory.CreateClient();
        (await anonymous.GetAsync(new Uri("/api/clips", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_late_undo_still_keeps_the_highlight_on_twitch()
    {
        var ids = await SeedAsync();
        _factory.Twitch.On(DeleteVideos, HttpStatusCode.OK, """{"data":["777"]}""");
        await Patch(ids["777"], "archived");
        _factory.Clock.Advance(TimeSpan.FromSeconds(8));
        // The outbox has already claimed the delete when the Undo arrives.
        await Db(c => c.Database.ExecuteSqlRawAsync("UPDATE outbox_messages SET status = 'processing'"));
        await Db(c => c.Database.ExecuteSqlRawAsync("UPDATE outbox_messages SET next_attempt_at = next_attempt_at - interval '10 minutes'"));

        (await Patch(ids["777"], "published")).StatusCode.ShouldBe(HttpStatusCode.OK);
        await _factory.Services.GetRequiredService<OutboxProcessor>().RunOnceAsync(CancellationToken.None);

        _factory.Twitch.Calls.ShouldNotContain(c => c.Route == DeleteVideos);
    }

    [Fact]
    public async Task A_sync_the_database_refuses_answers_with_a_sentence()
    {
        var longTitle = new string('x', 250);
        _factory.Twitch.On(ClipsRoute, HttpStatusCode.OK, """{"data":[],"pagination":{}}""")
            .On("GET api.twitch.tv/helix/videos", HttpStatusCode.OK, "{\"data\":[{\"id\":\"888\",\"title\":\"" + longTitle + "\",\"created_at\":\"2026-11-27T23:00:00Z\",\"duration\":\"1m0s\",\"view_count\":1}],\"pagination\":{}}");

        var response = await _client.PostAsync(new Uri("/api/clips/sync", UriKind.Relative), null);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Json(response)).GetProperty("title").GetString().ShouldBe("The clips could not be saved. Try again in a moment.");
    }

    [Fact]
    public async Task Import_all_from_twitch_reports_what_arrived()
    {
        _factory.Twitch.On(ClipsRoute, HttpStatusCode.OK, """{"data":[{"id":"old1","url":"https://clips.twitch.tv/old1","creator_name":"pixelpanda_","video_id":"","game_id":"","title":"Old one","view_count":50,"created_at":"2025-01-01T20:00:00Z","thumbnail_url":"https://t/old1.jpg","duration":20.0}],"pagination":{}}""")
            .On("GET api.twitch.tv/helix/videos", HttpStatusCode.OK, """{"data":[],"pagination":{}}""");

        var result = await Json(await _client.PostAsync(new Uri("/api/clips/import", UriKind.Relative), null));

        result.GetProperty("added").GetInt32().ShouldBe(1);
        (await Get("?status=published")).GetProperty("matching").GetInt32().ShouldBe(1);
    }
}
