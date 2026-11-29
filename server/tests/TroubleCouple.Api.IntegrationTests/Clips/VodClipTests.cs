using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Clips;

/// <summary>Decision D30: "Clip from VOD" on an ended stream (Twitch's Create Clip From VOD, open beta).</summary>
[Collection(DatabaseCollection.Name)]
public sealed class VodClipTests(PostgresFixture db) : IAsyncLifetime
{
    private const string Videos = "GET api.twitch.tv/helix/videos";
    private const string CreateFromVod = "POST api.twitch.tv/helix/videos/clips";
    private const string Created = """{"data":[{"id":"VodClipSlug","edit_url":"https://clips.twitch.tv/VodClipSlug/edit"}]}""";
    private HubFactory _factory = null!;
    private HttpClient _client = null!;
    private Guid _userId;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await Db(c => c.Database.ExecuteSqlRawAsync(
            "TRUNCATE clips, stream_stats, outbox_messages, streams, categories, audit_log, integrations, notification_preferences, user_preferences, user_roles, user_logins, users CASCADE"));
        _client = await _factory.CreateSignedInClientAsync();
        _userId = await Db(c => c.Users.Select(u => u.Id).SingleAsync());
        await Db(c => c.Database.ExecuteSqlRawAsync("UPDATE integrations SET scopes = array_append(array_remove(scopes, 'channel:manage:clips'), 'channel:manage:clips')"));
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

    private Task<HttpResponseMessage> Clip(Guid id, object body) => _client.PostAsJsonAsync($"/api/streams/{id}/clip", body);

    private static string Vod(string id, string streamId, string createdAt, string duration) =>
        "{\"id\":\"" + id + "\",\"stream_id\":\"" + streamId + "\",\"title\":\"BIRTHDAY STREAM\",\"created_at\":\"" + createdAt + "\",\"duration\":\"" + duration + "\",\"view_count\":40}";

    private Task<Guid> EndedStream() => Db(async c =>
    {
        var s = Broadcast.FromTwitchBroadcast("40000011", "Lethal with chat", new DateTimeOffset(2026, 11, 27, 19, 0, 0, TimeSpan.Zero), TimeSpan.FromHours(3), _userId);
        c.Streams.Add(s);
        await c.SaveChangesAsync();
        return s.Id;
    });

    [Fact]
    public async Task Clip_from_vod_finds_the_recording_and_sends_the_offset_in_it()
    {
        var id = await EndedStream();
        _factory.Twitch.On(Videos, HttpStatusCode.OK, "{\"data\":[" + Vod("v1", "40000011", "2026-11-27T19:00:30Z", "3h0m0s") + "]}")
            .On(CreateFromVod, HttpStatusCode.Accepted, Created);

        var response = await Clip(id, new { end = "1:00:00", duration = 20, title = "Big moment" });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Json(response)).GetProperty("editUrl").GetString().ShouldBe("https://clips.twitch.tv/VodClipSlug/edit");
        var query = _factory.Twitch.Calls.Single(c => c.Route == CreateFromVod).Query;
        // 20:00:00 is 59 min 30 s into a recording that started at 19:00:30.
        query.ShouldBe($"?broadcaster_id={HubFactory.OwnerTwitchUserId}&editor_id={HubFactory.OwnerTwitchUserId}&vod_id=v1&vod_offset=3570&duration=20&title=Big%20moment");
    }

    [Fact]
    public async Task A_joined_stream_uses_the_recording_of_the_part_that_covers_the_moment()
    {
        var id = await Db(async c =>
        {
            var first = Broadcast.FromTwitchBroadcast("316285967443", "BIRTHDAY STREAM", new DateTimeOffset(2026, 11, 24, 11, 55, 0, TimeSpan.Zero), TimeSpan.FromMinutes(186), _userId);
            var second = Broadcast.FromTwitchBroadcast("316286407123", "BIRTHDAY STREAM", new DateTimeOffset(2026, 11, 24, 15, 2, 0, TimeSpan.Zero), TimeSpan.FromMinutes(348), _userId);
            first.AbsorbContinuation(second, _factory.Clock.GetUtcNow());
            c.Streams.AddRange(first, second);
            await c.SaveChangesAsync();
            return first.Id;
        });
        _factory.Twitch.On(Videos, HttpStatusCode.OK, "{\"data\":[" + Vod("v2", "316286407123", "2026-11-24T15:02:00Z", "5h48m0s") + "," + Vod("v1", "316285967443", "2026-11-24T11:55:00Z", "3h6m0s") + "]}")
            .On(CreateFromVod, HttpStatusCode.Accepted, Created);

        (await Clip(id, new { end = "4:00:00", title = "Cake time" })).StatusCode.ShouldBe(HttpStatusCode.OK);

        // 15:55 is 53 minutes into the second recording; the length defaults to 30 seconds.
        _factory.Twitch.Calls.Single(c => c.Route == CreateFromVod).Query.ShouldContain("&vod_id=v2&vod_offset=3180&duration=30&");
    }

    [Theory]
    [InlineData("1:00:00", 90, "Big moment", "duration", "Choose a length from 5 to 60 seconds")]
    [InlineData("an hour", 20, "Big moment", "end", "Use h:mm:ss, for example 1:23:45")]
    [InlineData("0:00:10", 20, "Big moment", "end", "The clip ends 10 seconds into the stream, so it cannot be 20 seconds long")]
    [InlineData("4:00:00", 20, "Big moment", "end", "The stream lasted 3h, so the clip has to end before that")]
    [InlineData("1:00:00", 20, " ", "title", "Give the clip a title")]
    public async Task Wrong_input_names_the_field(string end, int duration, string title, string field, string message)
    {
        var id = await EndedStream();

        var response = await Clip(id, new { end, duration, title });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Json(response)).GetProperty("errors").GetProperty(field)[0].GetString().ShouldBe(message);
        _factory.Twitch.Calls.ShouldNotContain(c => c.Route == CreateFromVod);
    }

    [Fact]
    public async Task A_recording_twitch_no_longer_keeps_is_explained()
    {
        var id = await EndedStream();
        _factory.Twitch.On(Videos, HttpStatusCode.OK, """{"data":[]}""");

        var response = await Clip(id, new { end = "1:00:00", title = "Big moment" });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Json(response)).GetProperty("title").GetString().ShouldBe("Twitch no longer has the recording of that moment. Past broadcasts are kept for 14 days.");
    }

    [Fact]
    public async Task Without_the_permission_it_asks_to_sign_in_again()
    {
        var id = await EndedStream();
        await Db(c => c.Database.ExecuteSqlRawAsync("UPDATE integrations SET scopes = array_remove(scopes, 'channel:manage:clips')"));

        var response = await Clip(id, new { end = "1:00:00", title = "Big moment" });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Json(response)).GetProperty("title").GetString().ShouldBe("Twitch needs one more permission to make clips. Sign out and sign in again with Twitch.");
    }

    [Fact]
    public async Task Only_ended_streams_can_be_clipped()
    {
        var id = await Db(async c =>
        {
            var category = Category.Create("1234", "Lethal Company", "", _factory.Clock.GetUtcNow());
            c.Categories.Add(category);
            var at = new DateTimeOffset(2026, 12, 3, 19, 0, 0, TimeSpan.Zero);
            var planned = Broadcast.Create(new BroadcastDetails("Later", category.Id, at, 60, "", [], false), BroadcastStatuses.Scheduled, _userId, _factory.Clock.GetUtcNow());
            c.Streams.Add(planned);
            await c.SaveChangesAsync();
            return planned.Id;
        });

        var clip = await Clip(id, new { end = "0:30:00", title = "Big moment" });

        clip.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Json(clip)).GetProperty("title").GetString().ShouldBe("Only a stream that has ended can be clipped from its recording.");
    }
}
