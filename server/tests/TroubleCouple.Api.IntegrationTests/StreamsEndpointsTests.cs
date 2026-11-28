using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Application.Streams;
using TroubleCouple.Domain.Outbox;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public sealed class StreamsEndpointsTests(PostgresFixture db) : IAsyncLifetime
{
    private HubFactory _factory = null!;
    private HttpClient _client = null!;
    private Guid _categoryId;

    // The test clock is 28 Nov 2026 13:50 UTC; streams are planned in Amsterdam time (CET, UTC+1).
    private static object Body(string title = "Lethal Company with chat", string date = "2026-12-03", string time = "20:00", string status = "scheduled", Guid? category = null, string[]? tags = null) =>
        new { title, categoryId = category, date, time, durationMin = 180, status, description = "Quota or bust", tags = tags ?? ["English", "Co-op"], postDiscordAlert = true };

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await Db(c => c.Database.ExecuteSqlRawAsync(
            "TRUNCATE outbox_messages, streams, categories, audit_log, integrations, notification_preferences, user_preferences, user_roles, user_logins, users CASCADE"));
        _client = await _factory.CreateSignedInClientAsync();
        _categoryId = await Db(async c =>
        {
            var category = Category.Create("1234", "Lethal Company", "https://example.test/box.jpg", _factory.Clock.GetUtcNow());
            c.Categories.Add(category);
            await c.SaveChangesAsync();
            return category.Id;
        });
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

    private async Task<JsonElement> Create(object? body = null)
    {
        var response = await _client.PostAsJsonAsync("/api/streams", body ?? Body(category: _categoryId));
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await Json(response);
    }

    private Task<List<OutboxMessage>> Outbox() => Db(c => c.OutboxMessages.AsNoTracking().OrderBy(m => m.CreatedAt).ToListAsync());

    [Fact]
    public async Task Create_scheduled_enqueues_upsert_and_returns_pending_sync()
    {
        var response = await _client.PostAsJsonAsync("/api/streams", Body(category: _categoryId));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        response.Headers.Location!.ToString().ShouldStartWith("/api/streams/");
        response.Headers.ETag.ShouldNotBeNull();
        var stream = await Json(response);
        stream.GetProperty("startsAt").GetDateTimeOffset().ShouldBe(new DateTimeOffset(2026, 12, 3, 19, 0, 0, TimeSpan.Zero));
        stream.GetProperty("date").GetString().ShouldBe("2026-12-03");
        stream.GetProperty("time").GetString().ShouldBe("20:00");
        stream.GetProperty("status").GetString().ShouldBe("scheduled");
        stream.GetProperty("syncStatus").GetString().ShouldBe("pending");
        stream.GetProperty("category").GetProperty("name").GetString().ShouldBe("Lethal Company");
        stream.GetProperty("tags").EnumerateArray().Select(t => t.GetString()).ShouldBe(["English", "Co-op"]);
        stream.GetProperty("etag").GetString().ShouldBe(response.Headers.ETag!.Tag.Trim('"'));
        (await Outbox()).ShouldHaveSingleItem().Type.ShouldBe(TwitchSchedule.UpsertType);
        (await Db(c => c.Categories.SingleAsync())).LastUsedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task Create_draft_never_touches_twitch()
    {
        var stream = await Create(Body(status: "draft", category: _categoryId));

        stream.GetProperty("syncStatus").GetString().ShouldBe("not_synced");
        (await Outbox()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Validation_errors_use_field_names_and_prototype_copy()
    {
        var empty = await _client.PostAsJsonAsync("/api/streams", Body(title: " ", category: _categoryId));
        empty.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Json(empty)).GetProperty("errors").GetProperty("title")[0].GetString().ShouldBe("Give the stream a title so viewers know what to expect");

        var past = await _client.PostAsJsonAsync("/api/streams", Body(date: "2026-11-27", category: _categoryId));
        (await Json(past)).GetProperty("errors").GetProperty("startsAt")[0].GetString().ShouldBe("Pick a time in the future");

        var noDate = await _client.PostAsJsonAsync("/api/streams", Body(date: "next week", category: _categoryId));
        (await Json(noDate)).GetProperty("errors").GetProperty("date")[0].GetString().ShouldBe("Pick a date");

        var unknownCategory = await _client.PostAsJsonAsync("/api/streams", Body(category: Guid.NewGuid()));
        (await Json(unknownCategory)).GetProperty("errors").GetProperty("categoryId")[0].GetString().ShouldBe("Choose a category");
    }

    [Fact]
    public async Task Edit_needs_the_current_etag_and_queues_one_upsert()
    {
        var stream = await Create();
        var id = stream.GetProperty("id").GetGuid();

        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/streams/{id}") { Content = JsonContent.Create(Body(title: "Renamed", category: _categoryId)) };
        request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{stream.GetProperty("etag").GetString()}\""));
        var edited = await _client.SendAsync(request);

        edited.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Json(edited)).GetProperty("title").GetString().ShouldBe("Renamed");
        // The first upsert had not been sent yet, so the edit rides along with it.
        (await Outbox()).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Edit_after_the_outbox_synced_the_stream_keeps_the_etag()
    {
        // Found in the real exit check: syncing to Twitch must not count as "changed in another tab".
        var stream = await Create();
        _factory.Twitch.On("POST api.twitch.tv/helix/schedule/segment", HttpStatusCode.OK, """{"data":{"segments":[{"id":"seg-1"}]}}""");
        await _factory.Services.GetRequiredService<TroubleCouple.Infrastructure.Outbox.OutboxProcessor>().RunOnceAsync(CancellationToken.None);

        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/streams/{stream.GetProperty("id").GetGuid()}") { Content = JsonContent.Create(Body(title: "Renamed", category: _categoryId)) };
        request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{stream.GetProperty("etag").GetString()}\""));
        var edited = await _client.SendAsync(request);

        edited.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Stale_etag_is_rejected_with_412()
    {
        var stream = await Create();
        var id = stream.GetProperty("id").GetGuid();
        var etag = $"\"{stream.GetProperty("etag").GetString()}\"";

        using var first = new HttpRequestMessage(HttpMethod.Put, $"/api/streams/{id}") { Content = JsonContent.Create(Body(title: "Tab one", category: _categoryId)) };
        first.Headers.IfMatch.Add(new EntityTagHeaderValue(etag));
        (await _client.SendAsync(first)).StatusCode.ShouldBe(HttpStatusCode.OK);

        using var second = new HttpRequestMessage(HttpMethod.Put, $"/api/streams/{id}") { Content = JsonContent.Create(Body(title: "Tab two", category: _categoryId)) };
        second.Headers.IfMatch.Add(new EntityTagHeaderValue(etag));
        var stale = await _client.SendAsync(second);

        stale.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
        (await Json(stale)).GetProperty("title").GetString().ShouldBe("This stream changed in another tab. Reload to see the latest version");
    }

    [Fact]
    public async Task Publish_moves_a_draft_onto_the_twitch_schedule()
    {
        var draft = await Create(Body(status: "draft", category: _categoryId));

        var published = await _client.PostAsync(new Uri($"/api/streams/{draft.GetProperty("id").GetGuid()}/publish", UriKind.Relative), null);

        (await Json(published)).GetProperty("status").GetString().ShouldBe("scheduled");
        (await Outbox()).ShouldHaveSingleItem().Type.ShouldBe(TwitchSchedule.UpsertType);
    }

    [Fact]
    public async Task Cancel_keeps_the_reason_and_cancels_the_twitch_segment()
    {
        var stream = await Create();
        var id = stream.GetProperty("id").GetGuid();
        await Db(async c =>
        {
            (await c.Streams.SingleAsync()).SetSegment("seg-1");
            await c.OutboxMessages.ExecuteDeleteAsync();
            return await c.SaveChangesAsync();
        });

        var cancelled = await Json(await _client.PostAsJsonAsync($"/api/streams/{id}/cancel", new { reason = "Both down with the flu" }));

        cancelled.GetProperty("status").GetString().ShouldBe("cancelled");
        cancelled.GetProperty("cancelReason").GetString().ShouldBe("Both down with the flu");
        (await Outbox()).ShouldHaveSingleItem().Type.ShouldBe(TwitchSchedule.CancelType);
    }

    [Fact]
    public async Task Delete_then_restore_within_the_undo_window_never_reaches_twitch()
    {
        var stream = await Create();
        var id = stream.GetProperty("id").GetGuid();
        await Db(async c =>
        {
            (await c.Streams.SingleAsync()).SetSegment("seg-1");
            await c.OutboxMessages.ExecuteDeleteAsync();
            return await c.SaveChangesAsync();
        });

        (await _client.DeleteAsync(new Uri($"/api/streams/{id}", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _client.GetAsync(new Uri($"/api/streams/{id}", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var delete = (await Outbox()).ShouldHaveSingleItem();
        delete.Type.ShouldBe(TwitchSchedule.DeleteType);
        delete.NextAttemptAt.ShouldBe(_factory.Clock.GetUtcNow().AddSeconds(7));

        var restored = await _client.PostAsync(new Uri($"/api/streams/{id}/restore", UriKind.Relative), null);

        restored.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Outbox()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Calendar_range_returns_streams_and_empty_sessions()
    {
        await Create();
        await Create(Body(date: "2027-01-10", category: _categoryId));

        var december = await _client.GetFromJsonAsync<JsonElement>(new Uri("/api/streams?from=2026-11-30&to=2027-01-04", UriKind.Relative));

        december.GetProperty("streams").GetArrayLength().ShouldBe(1);
        december.GetProperty("sessions").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Upcoming_lists_planned_streams_soonest_first()
    {
        await Create(Body(title: "Later", date: "2026-12-10", category: _categoryId));
        await Create(Body(title: "Sooner", date: "2026-12-01", status: "draft", category: _categoryId));
        var gone = await Create(Body(title: "Deleted", category: _categoryId));
        await _client.DeleteAsync(new Uri($"/api/streams/{gone.GetProperty("id").GetGuid()}", UriKind.Relative));

        var upcoming = await _client.GetFromJsonAsync<JsonElement>(new Uri("/api/streams/upcoming", UriKind.Relative));

        upcoming.EnumerateArray().Select(s => s.GetProperty("title").GetString()).ShouldBe(["Sooner", "Later"]);
    }

    [Fact]
    public async Task Retry_sync_restarts_a_failed_message()
    {
        var stream = await Create();
        await Db(async c =>
        {
            (await c.OutboxMessages.SingleAsync()).FailPermanently("Invalid category_id", _factory.Clock.GetUtcNow());
            (await c.Streams.SingleAsync()).MarkSyncFailed("Invalid category_id");
            return await c.SaveChangesAsync();
        });

        var retried = await Json(await _client.PostAsync(new Uri($"/api/streams/{stream.GetProperty("id").GetGuid()}/sync", UriKind.Relative), null));

        retried.GetProperty("syncStatus").GetString().ShouldBe("pending");
        (await Outbox()).ShouldHaveSingleItem().Status.ShouldBe(OutboxStatuses.Pending);
    }

    private const string Videos = "GET api.twitch.tv/helix/videos";

    // Two past broadcasts on Twitch: one that was planned in the hub (26 Nov 20:00 Amsterdam) and one that was not.
    private const string PastJson = """
        {"data":[
          {"id":"2000","stream_id":"40000001","title":"Nightmare difficulty, no flashlights","created_at":"2026-11-26T19:04:00Z","duration":"3h15m0s","view_count":812},
          {"id":"2001","stream_id":"40000002","title":"Surprise Just Chatting","created_at":"2026-11-24T18:00:00Z","duration":"1h30m0s","view_count":240},
          {"id":"2002","stream_id":"40000003","title":"Live right now","created_at":"2026-11-28T13:00:00Z","duration":"0h50m0s","view_count":90}
        ]}
        """;

    [Fact]
    public async Task Import_adds_past_broadcasts_and_completes_the_streams_they_belong_to()
    {
        var planned = await Db(async c =>
        {
            var plannedAt = new DateTimeOffset(2026, 11, 26, 19, 0, 0, TimeSpan.Zero);
            var details = new BroadcastDetails("Phasmo nightmare", _categoryId, plannedAt, 180, "", [], true);
            var stream = Broadcast.Create(details, BroadcastStatuses.Scheduled, await c.Users.Select(u => u.Id).SingleAsync(), plannedAt.AddDays(-3));
            c.Streams.Add(stream);
            await c.SaveChangesAsync();
            return stream.Id;
        });
        _factory.Twitch.On(Videos, HttpStatusCode.OK, PastJson);

        var result = await Json(await _client.PostAsync(new Uri("/api/streams/import", UriKind.Relative), null));

        result.GetProperty("added").GetInt32().ShouldBe(1);
        result.GetProperty("completed").GetInt32().ShouldBe(1);
        var streams = await Db(c => c.Streams.AsNoTracking().OrderBy(s => s.StartsAt).ToListAsync());
        streams.Count.ShouldBe(2); // the broadcast that is still going is left for later
        streams[0].Title.ShouldBe("Surprise Just Chatting");
        streams[0].Status.ShouldBe(BroadcastStatuses.Ended);
        streams[0].CategoryId.ShouldBeNull();
        var completed = streams.Single(s => s.Id == planned);
        completed.Status.ShouldBe(BroadcastStatuses.Ended);
        completed.TwitchStreamId.ShouldBe("40000001");
        completed.DurationMin.ShouldBe(195);

        var past = await _client.GetFromJsonAsync<JsonElement>(new Uri("/api/streams/past", UriKind.Relative));
        past.GetProperty("items").GetArrayLength().ShouldBe(2);
        past.GetProperty("items")[1].GetProperty("category").ValueKind.ShouldBe(JsonValueKind.Null);
        // Both were broadcast on Twitch, so the detail panel can say so.
        past.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("twitchStreamId").GetString()).ShouldBe(["40000001", "40000002"]);

        var again = await Json(await _client.PostAsync(new Uri("/api/streams/import", UriKind.Relative), null));
        again.GetProperty("added").GetInt32().ShouldBe(0);
        again.GetProperty("alreadyKnown").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task A_past_broadcast_can_be_corrected_without_reaching_twitch()
    {
        _factory.Twitch.On(Videos, HttpStatusCode.OK, PastJson);
        await _client.PostAsync(new Uri("/api/streams/import", UriKind.Relative), null);
        var past = (await _client.GetFromJsonAsync<JsonElement>(new Uri("/api/streams/past", UriKind.Relative))).GetProperty("items")[0];

        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/streams/{past.GetProperty("id").GetGuid()}")
        {
            // Date and time are ignored for a past broadcast: they came from Twitch.
            Content = JsonContent.Create(new { title = "Phasmo nightmare", categoryId = _categoryId, date = "2026-12-31", time = "09:00", durationMin = 60, status = "scheduled", description = "With subs", tags = new[] { "Horror" }, postDiscordAlert = false }),
        };
        request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{past.GetProperty("etag").GetString()}\""));
        var response = await _client.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var corrected = await Json(response);
        corrected.GetProperty("title").GetString().ShouldBe("Phasmo nightmare");
        corrected.GetProperty("category").GetProperty("name").GetString().ShouldBe("Lethal Company");
        corrected.GetProperty("status").GetString().ShouldBe("ended");
        corrected.GetProperty("startsAt").GetDateTimeOffset().ShouldBe(past.GetProperty("startsAt").GetDateTimeOffset());
        corrected.GetProperty("durationMin").GetInt32().ShouldBe(past.GetProperty("durationMin").GetInt32());
        (await Outbox()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Past_streams_carry_their_stats()
    {
        var id = await Db(async c =>
        {
            var s = Broadcast.FromTwitchBroadcast("40000099", "Measured", _factory.Clock.GetUtcNow().AddDays(-1), TimeSpan.FromMinutes(120), await c.Users.Select(u => u.Id).SingleAsync());
            c.Streams.Add(s);
            c.StreamStats.Add(StreamStats.FromImport(s.Id, 212.4m, 388, 41, 4210, 120, _factory.Clock.GetUtcNow()));
            await c.SaveChangesAsync();
            return s.Id;
        });

        var stats = (await _client.GetFromJsonAsync<JsonElement>(new Uri($"/api/streams/{id}", UriKind.Relative))).GetProperty("stats");

        stats.GetProperty("avgViewers").GetDecimal().ShouldBe(212.4m);
        stats.GetProperty("peakViewers").GetInt32().ShouldBe(388);
        stats.GetProperty("followersGained").GetInt32().ShouldBe(41);
    }

    [Fact]
    public async Task Import_explains_when_twitch_is_not_connected()
    {
        await Db(c => c.Database.ExecuteSqlRawAsync("UPDATE integrations SET state = 'disconnected'"));

        var response = await _client.PostAsync(new Uri("/api/streams/import", UriKind.Relative), null);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Json(response)).GetProperty("title").GetString().ShouldBe("Twitch is not connected. Reconnect it in Settings to import past broadcasts.");
    }

    [Fact]
    public async Task Streams_need_a_session()
    {
        using var anonymous = _factory.CreateClient();
        (await anonymous.GetAsync(new Uri("/api/streams/upcoming", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
