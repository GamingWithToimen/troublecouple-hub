using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Shouldly;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Integrations.Twitch;

namespace TroubleCouple.Integrations.Tests.Twitch;

public sealed class TwitchApiTests
{
    private sealed class FakeTokens : ITwitchTokens
    {
        public int Refreshes { get; private set; }

        public string? InvalidReason { get; private set; }

        public string Token { get; private set; } = "old-token";

        public Task<TwitchCredentials> GetAsync(CancellationToken cancellationToken) => Task.FromResult(new TwitchCredentials("1357020422", Token));

        public Task<TwitchCredentials> RefreshAsync(CancellationToken cancellationToken)
        {
            Refreshes++;
            Token = "new-token";
            return GetAsync(cancellationToken);
        }

        public Task MarkInvalidAsync(string message, CancellationToken cancellationToken)
        {
            InvalidReason = message;
            return Task.CompletedTask;
        }
    }

    private readonly FakeHttp _http = new();
    private readonly FakeTokens _tokens = new();

    private TwitchApi Api() => new(
        new HttpClient(_http) { BaseAddress = new Uri("https://api.twitch.tv/helix/") },
        _tokens,
        Options.Create(new TwitchOptions { ClientId = "client-id" }));

    private static readonly TwitchSegment Segment = new(new DateTimeOffset(2026, 12, 3, 19, 0, 0, TimeSpan.Zero), 180, "Lethal Company with chat", "1234");

    [Fact]
    public async Task Search_maps_box_art_to_the_285x380_size()
    {
        _http.Reply(HttpStatusCode.OK, """{"data":[{"id":"1234","name":"Lethal Company","box_art_url":"https://static-cdn.jtvnw.net/ttv-boxart/1234-{width}x{height}.jpg"}]}""");

        var result = await Api().SearchCategoriesAsync("lethal", CancellationToken.None);

        result.ShouldHaveSingleItem().ShouldBe(new TwitchCategory("1234", "Lethal Company", "https://static-cdn.jtvnw.net/ttv-boxart/1234-285x380.jpg"));
        _http.Sent[0].Request.RequestUri!.ToString().ShouldBe("https://api.twitch.tv/helix/search/categories?query=lethal&first=20");
    }

    [Fact]
    public async Task Create_segment_posts_start_time_timezone_duration_title_category_and_returns_id()
    {
        _http.Reply(HttpStatusCode.OK, """{"data":{"segments":[{"id":"seg-1"}]}}""");

        var id = await Api().CreateSegmentAsync(Segment, CancellationToken.None);

        id.ShouldBe("seg-1");
        var (request, body) = _http.Sent.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Post);
        request.RequestUri!.ToString().ShouldBe("https://api.twitch.tv/helix/schedule/segment?broadcaster_id=1357020422");
        request.Headers.GetValues("Client-Id").ShouldBe(["client-id"]);
        request.Headers.Authorization!.ToString().ShouldBe("Bearer old-token");
        var json = JsonDocument.Parse(body!).RootElement;
        json.GetProperty("start_time").GetString().ShouldBe("2026-12-03T19:00:00Z");
        json.GetProperty("timezone").GetString().ShouldBe("Europe/Amsterdam");
        json.GetProperty("duration").GetString().ShouldBe("180");
        json.GetProperty("is_recurring").GetBoolean().ShouldBeFalse();
        json.GetProperty("category_id").GetString().ShouldBe("1234");
        json.GetProperty("title").GetString().ShouldBe("Lethal Company with chat");
    }

    [Fact]
    public async Task Update_and_cancel_patch_the_segment()
    {
        _http.Reply(HttpStatusCode.OK).Reply(HttpStatusCode.OK);

        await Api().UpdateSegmentAsync("seg-1", Segment, CancellationToken.None);
        await Api().CancelSegmentAsync("seg-1", CancellationToken.None);

        _http.Sent[0].Request.Method.ShouldBe(HttpMethod.Patch);
        _http.Sent[0].Request.RequestUri!.Query.ShouldBe("?broadcaster_id=1357020422&id=seg-1");
        JsonDocument.Parse(_http.Sent[1].Body!).RootElement.GetProperty("is_canceled").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Expired_token_is_refreshed_once_and_the_call_retried()
    {
        _http.Reply(HttpStatusCode.Unauthorized).Reply(HttpStatusCode.NoContent);

        await Api().DeleteSegmentAsync("seg-1", CancellationToken.None);

        _tokens.Refreshes.ShouldBe(1);
        _http.Sent.Count.ShouldBe(2);
        _http.Sent[1].Request.Headers.Authorization!.ToString().ShouldBe("Bearer new-token");
    }

    [Fact]
    public async Task Second_401_after_refresh_marks_the_integration_invalid()
    {
        _http.Reply(HttpStatusCode.Unauthorized).Reply(HttpStatusCode.Unauthorized);

        var error = await Should.ThrowAsync<TwitchNotConnectedException>(() => Api().DeleteSegmentAsync("seg-1", CancellationToken.None));

        _tokens.InvalidReason.ShouldBe("Twitch sign-in expired");
        error.Message.ShouldBe("Twitch sign-in expired");
    }

    [Fact]
    public async Task Client_error_throws_non_transient_with_twitch_message()
    {
        _http.Reply(HttpStatusCode.BadRequest, """{"error":"Bad Request","status":400,"message":"Invalid category_id"}""");

        var error = await Should.ThrowAsync<TwitchApiException>(() => Api().CreateSegmentAsync(Segment, CancellationToken.None));

        error.Status.ShouldBe(400);
        error.Message.ShouldBe("Invalid category_id");
        error.IsTransient.ShouldBeFalse();
    }

    [Fact]
    public async Task Server_errors_and_rate_limits_are_transient()
    {
        _http.Reply(HttpStatusCode.TooManyRequests);

        (await Should.ThrowAsync<TwitchApiException>(() => Api().CancelSegmentAsync("seg-1", CancellationToken.None))).IsTransient.ShouldBeTrue();
    }

    [Fact]
    public async Task Past_broadcasts_come_with_their_stream_id_start_and_length()
    {
        _http.Reply(HttpStatusCode.OK, """{"data":[{"id":"2000","stream_id":"40000001","title":"Nightmare difficulty","created_at":"2026-11-26T19:04:00Z","duration":"3h15m2s","view_count":812,"type":"archive"},{"id":"2001","stream_id":null,"title":"","created_at":"2026-11-25T19:00:00Z","duration":"42s","view_count":3,"type":"archive"}]}""");

        var result = await Api().GetPastBroadcastsAsync(CancellationToken.None);

        _http.Sent[0].Request.RequestUri!.ToString().ShouldBe("https://api.twitch.tv/helix/videos?user_id=1357020422&type=archive&first=100");
        result.Count.ShouldBe(2);
        result[0].ShouldBe(new TwitchPastBroadcast("2000", "40000001", "Nightmare difficulty", new DateTimeOffset(2026, 11, 26, 19, 4, 0, TimeSpan.Zero), new TimeSpan(3, 15, 2), 812));
        result[1].StreamId.ShouldBeNull();
        result[1].Length.ShouldBe(TimeSpan.FromSeconds(42));
    }

    [Fact]
    public async Task Live_stream_is_read_from_get_streams_and_null_when_offline()
    {
        _http.Reply(HttpStatusCode.OK, """{"data":[{"id":"40000011","title":"Lethal with chat","game_id":"1234","game_name":"Lethal Company","started_at":"2026-11-30T19:02:00Z","viewer_count":236}]}""")
             .Reply(HttpStatusCode.OK, """{"data":[]}""");

        var live = await Api().GetLiveStreamAsync(CancellationToken.None);
        var offline = await Api().GetLiveStreamAsync(CancellationToken.None);

        _http.Sent[0].Request.RequestUri!.ToString().ShouldBe("https://api.twitch.tv/helix/streams?user_id=1357020422");
        live.ShouldBe(new TwitchLiveStream("40000011", "Lethal with chat", "1234", "Lethal Company", new DateTimeOffset(2026, 11, 30, 19, 2, 0, TimeSpan.Zero), 236));
        offline.ShouldBeNull();
    }

    [Fact]
    public async Task Follower_and_subscriber_totals()
    {
        _http.Reply(HttpStatusCode.OK, """{"total":1212,"data":[]}""").Reply(HttpStatusCode.OK, """{"total":41,"points":44,"data":[]}""");

        (await Api().GetFollowerTotalAsync(CancellationToken.None)).ShouldBe(1212);
        (await Api().GetSubscriberTotalAsync(CancellationToken.None)).ShouldBe(41);

        _http.Sent[0].Request.RequestUri!.ToString().ShouldBe("https://api.twitch.tv/helix/channels/followers?broadcaster_id=1357020422&first=1");
        _http.Sent[1].Request.RequestUri!.ToString().ShouldBe("https://api.twitch.tv/helix/subscriptions?broadcaster_id=1357020422&first=1");
    }

    [Fact]
    public async Task EventSub_subscriptions_use_the_websocket_session_and_tolerate_duplicates()
    {
        _http.Reply(HttpStatusCode.Accepted).Reply(HttpStatusCode.Conflict, """{"message":"subscription already exists"}""");

        await Api().CreateEventSubSubscriptionAsync("stream.online", "1", new Dictionary<string, string> { ["broadcaster_user_id"] = "1357020422" }, "session-1", CancellationToken.None);
        await Api().CreateEventSubSubscriptionAsync("stream.online", "1", new Dictionary<string, string> { ["broadcaster_user_id"] = "1357020422" }, "session-1", CancellationToken.None);

        var body = JsonDocument.Parse(_http.Sent[0].Body!).RootElement;
        body.GetProperty("type").GetString().ShouldBe("stream.online");
        body.GetProperty("transport").GetProperty("method").GetString().ShouldBe("websocket");
        body.GetProperty("transport").GetProperty("session_id").GetString().ShouldBe("session-1");
        body.GetProperty("condition").GetProperty("broadcaster_user_id").GetString().ShouldBe("1357020422");
    }

    [Fact]
    public async Task A_category_is_looked_up_by_id()
    {
        _http.Reply(HttpStatusCode.OK, """{"data":[{"id":"1234","name":"Lethal Company","box_art_url":"https://x/1234-{width}x{height}.jpg"}]}""");

        (await Api().GetCategoryAsync("1234", CancellationToken.None)).ShouldBe(new TwitchCategory("1234", "Lethal Company", "https://x/1234-285x380.jpg"));
        _http.Sent[0].Request.RequestUri!.ToString().ShouldBe("https://api.twitch.tv/helix/games?id=1234");
    }
    private static string ClipJson(string id, int views = 5) =>
        $$"""{"id":"{{id}}","url":"https://clips.twitch.tv/{{id}}","creator_name":"pixelpanda_","video_id":"2201","game_id":"1234","title":"Quota or divorce","view_count":{{views}},"created_at":"2026-11-28T20:00:00Z","thumbnail_url":"https://clips.test/{{id}}.jpg","duration":28.4}""";

    [Fact]
    public async Task Clips_follow_the_pagination_cursor()
    {
        _http.Reply(HttpStatusCode.OK, "{\"data\":[" + ClipJson("A") + "," + ClipJson("B") + "],\"pagination\":{\"cursor\":\"next-page\"}}")
            .Reply(HttpStatusCode.OK, "{\"data\":[" + ClipJson("C", 9) + "],\"pagination\":{}}");

        var clips = await Api().GetClipsAsync(new DateTimeOffset(2026, 11, 26, 20, 0, 0, TimeSpan.Zero), CancellationToken.None);

        clips.Select(c => c.Id).ShouldBe(["A", "B", "C"]);
        clips[2].ShouldBe(new TwitchClip("C", "Quota or divorce", "pixelpanda_", "1234", "2201", new DateTimeOffset(2026, 11, 28, 20, 0, 0, TimeSpan.Zero), 28.4, 9, "https://clips.test/C.jpg", "https://clips.twitch.tv/C"));
        _http.Sent[0].Request.RequestUri!.ToString().ShouldBe("https://api.twitch.tv/helix/clips?broadcaster_id=1357020422&started_at=2026-11-26T20%3A00%3A00Z&first=100");
        _http.Sent[1].Request.RequestUri!.ToString().ShouldEndWith("&first=100&after=next-page");
    }

    [Fact]
    public async Task Clips_by_id_are_requested_100_at_a_time()
    {
        _http.Reply(HttpStatusCode.OK, "{\"data\":[" + ClipJson("c0") + "]}").Reply(HttpStatusCode.OK, "{\"data\":[" + ClipJson("c100") + "]}");
        var ids = Enumerable.Range(0, 150).Select(i => $"c{i}").ToList();

        var clips = await Api().GetClipsByIdAsync(ids, CancellationToken.None);

        clips.Count.ShouldBe(2);
        _http.Sent.Count.ShouldBe(2);
        _http.Sent[0].Request.RequestUri!.Query.Split("id=").Length.ShouldBe(101);
        _http.Sent[1].Request.RequestUri!.Query.Split("id=").Length.ShouldBe(51);
    }

    [Fact]
    public async Task Highlight_durations_become_seconds()
    {
        _http.Reply(HttpStatusCode.OK, """{"data":[{"id":"777","title":"Best of November","created_at":"2026-11-27T10:00:00Z","duration":"1h2m3s","view_count":40,"thumbnail_url":"https://vod.test/%{width}x%{height}.jpg","url":"https://www.twitch.tv/videos/777","type":"highlight"}],"pagination":{}}""");

        var highlight = (await Api().GetHighlightsAsync(CancellationToken.None)).ShouldHaveSingleItem();

        highlight.DurationSec.ShouldBe(3723);
        highlight.ThumbnailUrl.ShouldBe("https://vod.test/480x272.jpg");
        _http.Sent[0].Request.RequestUri!.ToString().ShouldBe("https://api.twitch.tv/helix/videos?user_id=1357020422&type=highlight&first=100");
    }

    [Fact]
    public async Task Delete_videos_sends_the_ids()
    {
        _http.Reply(HttpStatusCode.OK, """{"data":["777"]}""");

        await Api().DeleteVideosAsync(["777", "778"], CancellationToken.None);

        var (request, _) = _http.Sent.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Delete);
        request.RequestUri!.ToString().ShouldBe("https://api.twitch.tv/helix/videos?id=777&id=778");
    }

    [Fact]
    public async Task Clips_without_a_start_date_ask_for_the_whole_channel()
    {
        _http.Reply(HttpStatusCode.OK, "{\"data\":[" + ClipJson("old") + "],\"pagination\":{}}");

        var clips = await Api().GetClipsAsync(null, CancellationToken.None);

        clips.ShouldHaveSingleItem().Id.ShouldBe("old");
        _http.Sent[0].Request.RequestUri!.ToString().ShouldBe("https://api.twitch.tv/helix/clips?broadcaster_id=1357020422&first=100");
    }
}
