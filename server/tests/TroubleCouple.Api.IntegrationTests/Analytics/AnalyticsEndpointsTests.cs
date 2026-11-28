using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Domain.Analytics;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Analytics;

[Collection(DatabaseCollection.Name)]
public sealed class AnalyticsEndpointsTests(PostgresFixture db) : IAsyncLifetime
{
    private HubFactory _factory = null!;
    private HttpClient _client = null!;
    private Guid _lethal;
    private Guid _phasmo;

    // Clock: Sat 28 Nov 2026 13:50 UTC. 7d = 21 Nov 13:50 → now; the 7 days before = 14 → 21 Nov.
    private DateTimeOffset Now => _factory.Clock.GetUtcNow();

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await Db(c => c.Database.ExecuteSqlRawAsync(
            "TRUNCATE channel_daily_stats, stream_viewer_samples, stream_stats, outbox_messages, streams, categories, audit_log, integrations, notification_preferences, user_preferences, user_roles, user_logins, users CASCADE"));
        _client = await _factory.CreateSignedInClientAsync();
        (_lethal, _phasmo) = await Db(async c =>
        {
            var l = Category.Create("1", "Lethal Company", "", Now);
            var p = Category.Create("2", "Phasmophobia", "", Now);
            c.Categories.AddRange(l, p);
            await c.SaveChangesAsync();
            return (l.Id, p.Id);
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

    /// <summary>An ended stream with stats; minute samples follow the given viewer curve when provided.</summary>
    private Task<Guid> Ended(string title, Guid? category, DateTimeOffset startedAt, int minutes, decimal avg, int peak, int followers, int[]? curve = null) => Db(async c =>
    {
        var s = Broadcast.FromTwitchBroadcast(Guid.NewGuid().ToString("N"), title, startedAt, TimeSpan.FromMinutes(minutes), await c.Users.Select(u => u.Id).SingleAsync());
        if (category is { } cat)
        {
            s.CorrectRecord(title, cat, "", []);
        }

        c.Streams.Add(s);
        c.StreamStats.Add(StreamStats.FromImport(s.Id, avg, peak, followers, 100, minutes, Now));
        for (var i = 0; i < (curve?.Length ?? 0); i++)
        {
            c.ViewerSamples.Add(ViewerSample.Record(s.Id, startedAt.AddMinutes(i * 15), curve![i], 0, null));
        }

        await c.SaveChangesAsync();
        return s.Id;
    });

    private async Task<JsonElement> Get(string path) => (await _client.GetFromJsonAsync<JsonElement>(new Uri(path, UriKind.Relative)))!;

    [Fact]
    public async Task Summary_compares_the_range_with_the_period_before()
    {
        await Ended("A", _lethal, Now.AddDays(-2), 180, 200, 300, 20);
        await Ended("B", _phasmo, Now.AddDays(-5), 120, 100, 150, 10);
        await Ended("Before", _lethal, Now.AddDays(-10), 60, 50, 80, 5);

        var summary = await Get("/api/analytics/summary?range=7d");

        var current = summary.GetProperty("current");
        current.GetProperty("avgViewers").GetDecimal().ShouldBe(150m);
        current.GetProperty("peakViewers").GetInt32().ShouldBe(300);
        current.GetProperty("followersGained").GetInt32().ShouldBe(30);
        current.GetProperty("hoursStreamed").GetDecimal().ShouldBe(5m);
        current.GetProperty("streams").GetInt32().ShouldBe(2);
        summary.GetProperty("previous").GetProperty("avgViewers").GetDecimal().ShouldBe(50m);
        // Sparklines are in date order.
        summary.GetProperty("sparklines").GetProperty("avgViewers").EnumerateArray().Select(v => v.GetDecimal()).ShouldBe([100m, 200m]);
    }

    [Fact]
    public async Task Empty_range_returns_zeros_and_empty_series()
    {
        var summary = await Get("/api/analytics/summary?range=30d");
        summary.GetProperty("current").GetProperty("avgViewers").GetDecimal().ShouldBe(0m);
        summary.GetProperty("current").GetProperty("streams").GetInt32().ShouldBe(0);

        (await Get("/api/analytics/streams?range=30d")).GetArrayLength().ShouldBe(0);
        (await Get("/api/analytics/categories?range=30d")).GetArrayLength().ShouldBe(0);
        (await Get("/api/analytics/best-streams?range=30d")).GetArrayLength().ShouldBe(0);
        (await Get("/api/analytics/retention")).GetProperty("last").GetArrayLength().ShouldBe(0);
        var heat = await Get("/api/analytics/audience-heatmap?range=30d");
        heat.GetArrayLength().ShouldBe(56);
        heat.EnumerateArray().ShouldAllBe(c => c.GetProperty("value").ValueKind == JsonValueKind.Null);
    }

    [Fact]
    public async Task Per_stream_points_and_monthly_points_for_twelve_months()
    {
        await Ended("Recent", _lethal, Now.AddDays(-2), 180, 200, 300, 20);
        await Ended("Older", _lethal, Now.AddDays(-3), 180, 100, 120, 4);
        await Ended("Last month", _phasmo, new DateTimeOffset(2026, 10, 15, 19, 0, 0, TimeSpan.Zero), 120, 80, 90, 6);

        var week = await Get("/api/analytics/streams?range=7d");
        week.EnumerateArray().Select(p => p.GetProperty("avg").GetDecimal()).ShouldBe([100m, 200m]);
        week[1].GetProperty("label").GetString().ShouldBe("26 Nov");

        var year = await Get("/api/analytics/streams?range=12m");
        year.EnumerateArray().Select(p => p.GetProperty("label").GetString()).ShouldBe(["Oct", "Nov"]);
        year[1].GetProperty("avg").GetDecimal().ShouldBe(150m);
        year[1].GetProperty("peak").GetInt32().ShouldBe(300);
        year[1].GetProperty("followers").GetInt32().ShouldBe(24);

        (await Get("/api/analytics/streams?last=1"))[0].GetProperty("label").GetString().ShouldBe("26 Nov");
    }

    [Fact]
    public async Task Categories_rank_by_hours_and_best_streams_by_average()
    {
        await Ended("Big Lethal", _lethal, Now.AddDays(-2), 240, 220, 300, 20);
        await Ended("Small Phasmo", _phasmo, Now.AddDays(-3), 60, 300, 400, 5);
        await Ended("No game", null, Now.AddDays(-4), 30, 10, 12, 0);

        var cats = await Get("/api/analytics/categories?range=7d");
        cats.EnumerateArray().Select(c => c.GetProperty("game").GetString()).ShouldBe(["Lethal Company", "Phasmophobia", "Twitch broadcast"]);
        cats[0].GetProperty("hours").GetDecimal().ShouldBe(4m);

        var best = await Get("/api/analytics/best-streams?range=7d&limit=2");
        best.EnumerateArray().Select(b => b.GetProperty("title").GetString()).ShouldBe(["Small Phasmo", "Big Lethal"]);
    }

    [Fact]
    public async Task Audience_over_the_stream_compares_the_last_stream_with_the_30_day_average()
    {
        await Ended("Earlier", _lethal, Now.AddDays(-6), 60, 50, 100, 1, curve: [100, 50, 50, 25, 25]);
        await Ended("Last", _lethal, Now.AddDays(-1), 60, 80, 200, 1, curve: [200, 150, 100, 100, 50]);

        var retention = await Get("/api/analytics/retention");

        retention.GetProperty("streamTitle").GetString().ShouldBe("Last");
        retention.GetProperty("minutes").EnumerateArray().Select(m => m.GetInt32()).Take(5).ShouldBe([0, 15, 30, 45, 60]);
        retention.GetProperty("last").EnumerateArray().Select(v => v.GetDecimal()).ShouldBe([100m, 75m, 50m, 50m, 25m]);
        retention.GetProperty("average").EnumerateArray().Select(v => v.GetDecimal()).ShouldBe([100m, 62.5m, 50m, 37.5m, 25m]);
    }

    [Fact]
    public async Task The_heatmap_shows_average_viewers_by_start_day_and_hour()
    {
        // Thu 26 Nov 20:00 Amsterdam (19:00 UTC), 200 avg; Tue 24 Nov 19:00 Amsterdam, 100 avg.
        await Ended("Thu", _lethal, new DateTimeOffset(2026, 11, 26, 19, 0, 0, TimeSpan.Zero), 60, 200, 250, 1);
        await Ended("Tue", _lethal, new DateTimeOffset(2026, 11, 24, 18, 0, 0, TimeSpan.Zero), 60, 100, 150, 1);

        var cells = (await Get("/api/analytics/audience-heatmap?range=7d")).EnumerateArray().ToList();

        var thu = cells.Single(c => c.GetProperty("day").GetString() == "Thu" && c.GetProperty("hour").GetInt32() == 20);
        thu.GetProperty("value").GetDecimal().ShouldBe(1m);
        thu.GetProperty("avgViewers").GetDecimal().ShouldBe(200m);
        cells.Single(c => c.GetProperty("day").GetString() == "Tue" && c.GetProperty("hour").GetInt32() == 19).GetProperty("value").GetDecimal().ShouldBe(0.5m);
    }

    [Fact]
    public async Task Growth_uses_the_last_snapshot_of_each_month()
    {
        await Db(async c =>
        {
            var oct = ChannelDailyStats.Snapshot(new DateOnly(2026, 10, 31), 1100, 30, null, 0);
            var nov1 = ChannelDailyStats.Snapshot(new DateOnly(2026, 11, 1), 1110, 30, oct, 0);
            var nov27 = ChannelDailyStats.Snapshot(new DateOnly(2026, 11, 27), 1200, 40, nov1, 0);
            c.ChannelDailyStats.AddRange(oct, nov1, nov27);
            return await c.SaveChangesAsync();
        });

        var growth = await Get("/api/analytics/growth?months=12");

        growth.EnumerateArray().Select(g => (g.GetProperty("month").GetString(), g.GetProperty("followers").GetInt32())).ShouldBe([("2026-10", 1100), ("2026-11", 1200)]);
        growth[0].GetProperty("discordMembers").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Export_returns_the_streams_of_the_range_as_csv()
    {
        await Ended("Lethal, with chat", _lethal, Now.AddDays(-2), 180, 200, 300, 20);

        var response = await _client.GetAsync(new Uri("/api/analytics/export?range=7d", UriKind.Relative));

        response.Content.Headers.ContentType!.MediaType.ShouldBe("text/csv");
        var lines = (await response.Content.ReadAsStringAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        lines[0].TrimEnd('\r').ShouldBe("Date,Start,Title,Category,Length (min),Average viewers,Peak viewers,Followers gained");
        lines[1].ShouldContain("\"Lethal, with chat\"");
        lines[1].ShouldContain(",200,300,20");
    }
}
