using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests;

/// <summary>POST /api/streams/import-csv: the Creator Dashboard "Analytics and Revenue by day" export (D27, D28).</summary>
[Collection(DatabaseCollection.Name)]
public sealed class CsvImportTests(PostgresFixture db) : IAsyncLifetime
{
    // The test clock is 28 Nov 2026 13:50 UTC; Amsterdam is CET (UTC+1).
    private const string Header = "Date,Average Viewers,Follows,Minutes Streamed,Minutes Watched,Max Viewers,Chat Messages,Sub Revenue";

    private HubFactory _factory = null!;
    private HttpClient _client = null!;
    private Guid _userId;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await Db(c => c.Database.ExecuteSqlRawAsync(
            "TRUNCATE outbox_messages, streams, categories, audit_log, integrations, notification_preferences, user_preferences, user_roles, user_logins, users CASCADE"));
        _client = await _factory.CreateSignedInClientAsync();
        _userId = await Db(c => c.Users.Select(u => u.Id).SingleAsync());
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

    private async Task<HttpResponseMessage> Upload(string csv)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        form.Add(file, "file", "Analytics and Revenue by day.csv");
        return await _client.PostAsync(new Uri("/api/streams/import-csv", UriKind.Relative), form);
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>())!;

    private static readonly string Export = string.Join("\r\n",
        Header,
        "Sun Nov 15 2026,3.16,0,145,458,5,19,\"1,99\"",
        "Mon Nov 16 2026,0,0,0,0,0,0,0",
        "Sat Nov 21 2026,0.96,0,80,77,3,6,0",
        "Tue Nov 24 2026,7.33,2,535,3921,13,272,0",
        "Sat Nov 28 2026,9,1,60,540,12,30,0") + "\r\n";

    /// <summary>An ended stream on 24 Nov and a planned 21 Nov stream the hub never saw going live.</summary>
    private async Task<(Guid Ended, Guid Planned)> SeedAsync() => await Db(async c =>
    {
        var ended = Broadcast.FromTwitchBroadcast("40000010", "Birthday stream", new DateTimeOffset(2026, 11, 24, 19, 0, 0, TimeSpan.Zero), TimeSpan.FromMinutes(530), _userId);
        var category = Category.Create("509658", "Just Chatting", "https://example.test/box.jpg", _factory.Clock.GetUtcNow());
        c.Categories.Add(category);
        var plannedAt = new DateTimeOffset(2026, 11, 21, 19, 0, 0, TimeSpan.Zero);
        var planned = Broadcast.Create(new BroadcastDetails("Saturday chill", category.Id, plannedAt, 90, "", [], false), BroadcastStatuses.Scheduled, _userId, plannedAt.AddDays(-5));
        c.Streams.AddRange(ended, planned);
        await c.SaveChangesAsync();
        return (ended.Id, planned.Id);
    });

    [Fact]
    public async Task Each_streamed_day_gives_its_numbers_to_its_stream_or_becomes_one()
    {
        var (ended, planned) = await SeedAsync();

        var response = await Upload(Export);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var result = await Json(response);
        result.GetProperty("added").GetInt32().ShouldBe(1);
        result.GetProperty("updated").GetInt32().ShouldBe(2);
        result.GetProperty("kept").GetInt32().ShouldBe(0);
        result.GetProperty("skippedDays").GetArrayLength().ShouldBe(0);

        var streams = await Db(c => c.Streams.AsNoTracking().OrderBy(s => s.StartsAt).ToListAsync());
        var stats = await Db(c => c.StreamStats.AsNoTracking().ToDictionaryAsync(s => s.StreamId));
        streams.Count.ShouldBe(3); // 16 Nov streamed nothing; 28 Nov is today and may still be going

        var created = streams[0];
        created.Title.ShouldBe("Twitch stream");
        created.Status.ShouldBe(BroadcastStatuses.Ended);
        created.StartsAt.ShouldBe(new DateTimeOffset(2026, 11, 15, 11, 0, 0, TimeSpan.Zero)); // 12:00 Amsterdam
        created.DurationMin.ShouldBe(145);
        created.ActualStartedAt.ShouldBeNull();
        created.Description.ShouldContain("start time is not known");
        stats[created.Id].AvgViewers.ShouldBe(3.2m);
        stats[created.Id].PeakViewers.ShouldBe(5);
        stats[created.Id].ChatMessages.ShouldBe(19);

        var completed = streams.Single(s => s.Id == planned);
        completed.Status.ShouldBe(BroadcastStatuses.Ended);
        completed.DurationMin.ShouldBe(80);
        stats[planned].AvgViewers.ShouldBe(1.0m);

        stats[ended].AvgViewers.ShouldBe(7.3m);
        stats[ended].PeakViewers.ShouldBe(13);
        stats[ended].FollowersGained.ShouldBe(2);
        stats[ended].ChatMessages.ShouldBe(272);
        stats[ended].MinutesLive.ShouldBe(535);
    }

    [Fact]
    public async Task Importing_the_same_file_again_changes_nothing()
    {
        await SeedAsync();
        (await Upload(Export)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var before = await Db(c => c.StreamStats.AsNoTracking().OrderBy(s => s.StreamId).Select(s => new { s.StreamId, s.AvgViewers, s.PeakViewers, s.FollowersGained }).ToListAsync());

        var again = await Json(await Upload(Export));

        again.GetProperty("added").GetInt32().ShouldBe(0);
        again.GetProperty("updated").GetInt32().ShouldBe(3);
        (await Db(c => c.Streams.CountAsync())).ShouldBe(3);
        var after = await Db(c => c.StreamStats.AsNoTracking().OrderBy(s => s.StreamId).Select(s => new { s.StreamId, s.AvgViewers, s.PeakViewers, s.FollowersGained }).ToListAsync());
        after.ShouldBe(before);
    }

    [Fact]
    public async Task Csv_without_required_columns_is_rejected_with_their_names()
    {
        await SeedAsync();

        var response = await Upload("Datum,Gemiddelde kijkers,Follows\r\nzo 15 nov 2026,3,0\r\n");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var message = (await Json(response)).GetProperty("errors").GetProperty("file")[0].GetString();
        message.ShouldStartWith("The CSV is missing these columns: Date, Average Viewers, Max Viewers, Minutes Streamed.");
        (await Db(c => c.StreamStats.CountAsync())).ShouldBe(0);
        (await Db(c => c.Streams.CountAsync())).ShouldBe(2);
    }

    [Fact]
    public async Task A_bad_row_names_the_row_and_imports_nothing()
    {
        var response = await Upload($"{Header}\r\nSun Nov 15 2026,3.16,0,145,458,5,19,0\r\nMon Nov 16 2026,lots,0,60,0,5,0,0\r\n");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Json(response)).GetProperty("errors").GetProperty("file")[0].GetString().ShouldBe("Row 3: Average Viewers \"lots\" is not a number.");
        (await Db(c => c.Streams.CountAsync())).ShouldBe(0);
    }

    [Fact]
    public async Task A_file_over_1_MB_is_refused()
    {
        var big = Header + "\r\n" + string.Concat(Enumerable.Repeat("Sun Nov 15 2026,0,0,0,0,0,0,0\r\n", 40_000));

        var response = await Upload(big);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Json(response)).GetProperty("errors").GetProperty("file")[0].GetString().ShouldBe("The file is larger than 1 MB. Export a shorter period from the Creator Dashboard.");
    }

    [Fact]
    public async Task Days_with_two_streams_are_skipped_and_streams_the_hub_measured_keep_their_numbers()
    {
        await Db(async c =>
        {
            var morning = Broadcast.FromTwitchBroadcast("40000020", "Morning", new DateTimeOffset(2026, 11, 15, 9, 0, 0, TimeSpan.Zero), TimeSpan.FromMinutes(60), _userId);
            var evening = Broadcast.FromTwitchBroadcast("40000021", "Evening", new DateTimeOffset(2026, 11, 15, 19, 0, 0, TimeSpan.Zero), TimeSpan.FromMinutes(85), _userId);
            var measured = Broadcast.FromTwitchBroadcast("40000022", "Measured", new DateTimeOffset(2026, 11, 24, 19, 0, 0, TimeSpan.Zero), TimeSpan.FromMinutes(535), _userId);
            c.Streams.AddRange(morning, evening, measured);
            c.ViewerSamples.Add(ViewerSample.Record(measured.Id, new DateTimeOffset(2026, 11, 24, 19, 1, 0, TimeSpan.Zero), 11, 4, null));
            c.StreamStats.Add(StreamStats.FromImport(measured.Id, 11m, 11, 3, 4, 1, _factory.Clock.GetUtcNow()));
            await c.SaveChangesAsync();
            return 0;
        });

        var result = await Json(await Upload(Export));

        result.GetProperty("skippedDays").EnumerateArray().Select(d => d.GetString()).ShouldBe(["2026-11-15"]);
        result.GetProperty("kept").GetInt32().ShouldBe(1);
        var measured = await Db(c => c.Streams.AsNoTracking().Where(s => s.Title == "Measured").Join(c.StreamStats, s => s.Id, st => st.StreamId, (s, st) => st).SingleAsync());
        measured.AvgViewers.ShouldBe(11m);
        measured.PeakViewers.ShouldBe(11);
    }

    [Fact]
    public async Task Days_without_a_start_time_stay_out_of_the_start_time_heatmap()
    {
        await SeedAsync();
        (await Upload(Export)).StatusCode.ShouldBe(HttpStatusCode.OK);
        // The CSV day (15 Nov, 3.2 avg) has no known start time; the 24 Nov stream (7.3 avg) is the best real cell.
        await Db(c => c.Database.ExecuteSqlRawAsync("UPDATE stream_stats SET avg_viewers = 100 WHERE stream_id IN (SELECT id FROM streams WHERE title = 'Twitch stream')"));

        var cells = await _client.GetFromJsonAsync<JsonElement>(new Uri("/api/analytics/audience-heatmap?range=30d", UriKind.Relative));

        var tuesday = cells.EnumerateArray().Single(c => c.GetProperty("day").GetString() == "Tue" && c.GetProperty("hour").GetInt32() == 20);
        tuesday.GetProperty("value").GetDecimal().ShouldBe(1m);
    }

    [Fact]
    public async Task A_restarted_stream_is_joined_into_one_stream_with_the_day_totals()
    {
        await Db(async c =>
        {
            c.Streams.Add(Broadcast.FromTwitchBroadcast("316285967443", "BIRTHDAY STREAM", new DateTimeOffset(2026, 11, 24, 11, 55, 0, TimeSpan.Zero), TimeSpan.FromMinutes(186), _userId));
            c.Streams.Add(Broadcast.FromTwitchBroadcast("316286407123", "Birthday stream ", new DateTimeOffset(2026, 11, 24, 15, 2, 0, TimeSpan.Zero), TimeSpan.FromMinutes(348), _userId));
            return await c.SaveChangesAsync();
        });

        var result = await Json(await Upload(Export));

        result.GetProperty("merged").GetInt32().ShouldBe(1);
        result.GetProperty("skippedDays").GetArrayLength().ShouldBe(0);
        var day = await Db(c => c.Streams.AsNoTracking().Where(s => s.Title.StartsWith("BIRTHDAY") || s.Title.StartsWith("Birthday")).OrderBy(s => s.StartsAt).ToListAsync());
        day[0].DeletedAt.ShouldBeNull();
        day[0].DurationMin.ShouldBe(535);
        day[1].DeletedAt.ShouldNotBeNull();
        var stats = await Db(c => c.StreamStats.AsNoTracking().Where(st => st.StreamId == day[0].Id || st.StreamId == day[1].Id).ToListAsync());
        stats.ShouldHaveSingleItem().StreamId.ShouldBe(day[0].Id);
        stats[0].AvgViewers.ShouldBe(7.3m);
        stats[0].PeakViewers.ShouldBe(13);
        stats[0].ChatMessages.ShouldBe(272);

        // Importing the same file again leaves the joined stream as it is.
        var again = await Json(await Upload(Export));
        again.GetProperty("merged").GetInt32().ShouldBe(0);
        (await Db(c => c.Streams.CountAsync(s => s.DeletedAt == null && (s.Title.StartsWith("BIRTHDAY") || s.Title.StartsWith("Birthday"))))).ShouldBe(1);
    }

    [Fact]
    public async Task Import_from_twitch_does_not_bring_back_a_joined_part()
    {
        await Db(async c =>
        {
            c.Streams.Add(Broadcast.FromTwitchBroadcast("316285967443", "BIRTHDAY STREAM", new DateTimeOffset(2026, 11, 24, 11, 55, 0, TimeSpan.Zero), TimeSpan.FromMinutes(186), _userId));
            c.Streams.Add(Broadcast.FromTwitchBroadcast("316286407123", "BIRTHDAY STREAM", new DateTimeOffset(2026, 11, 24, 15, 2, 0, TimeSpan.Zero), TimeSpan.FromMinutes(348), _userId));
            return await c.SaveChangesAsync();
        });
        (await Upload(Export)).StatusCode.ShouldBe(HttpStatusCode.OK);
        _factory.Twitch.On("GET api.twitch.tv/helix/videos", HttpStatusCode.OK,
            """{"data":[{"id":"v2","stream_id":"316286407123","title":"BIRTHDAY STREAM","created_at":"2026-11-24T15:02:00Z","duration":"5h48m0s","view_count":40}]}""");

        var result = await Json(await _client.PostAsync(new Uri("/api/streams/import", UriKind.Relative), null));

        result.GetProperty("added").GetInt32().ShouldBe(0);
        result.GetProperty("alreadyKnown").GetInt32().ShouldBe(1);
    }
}
