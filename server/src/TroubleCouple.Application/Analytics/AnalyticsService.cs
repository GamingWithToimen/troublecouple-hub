using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Analytics;

public sealed record PeriodDto(decimal AvgViewers, int PeakViewers, int FollowersGained, decimal HoursStreamed, int Streams);

public sealed record SparklinesDto(IReadOnlyList<decimal> AvgViewers, IReadOnlyList<int> PeakViewers, IReadOnlyList<int> FollowersGained, IReadOnlyList<int> MinutesStreamed);

/// <summary>Average watch time is not here: Twitch does not provide it and decision D9 removed the tile.</summary>
public sealed record SummaryDto(PeriodDto Current, PeriodDto Previous, SparklinesDto Sparklines);

public sealed record StreamPointDto(string Label, string Tooltip, decimal Avg, int Peak, int Followers, Guid? StreamId);

public sealed record RetentionDto(string? StreamTitle, IReadOnlyList<int> Minutes, IReadOnlyList<decimal> Last, IReadOnlyList<decimal> Average);

public sealed record CategoryRowDto(string Game, decimal Hours, decimal AvgViewers);

public sealed record GrowthPointDto(string Month, int Followers, int? DiscordMembers);

public sealed record BestStreamDto(Guid StreamId, string Title, string Category, DateTimeOffset StartsAt, decimal Avg, int Peak, int DurationMin, int Followers);

public sealed record HeatCellDto(string Day, int Hour, decimal? Value, decimal? AvgViewers);

/// <summary>Chart-ready analytics (api.md §11) from the hub's own measurements (decision D9) and imported stats (D27).</summary>
public sealed class AnalyticsService(IAppDbContext db, TimeProvider clock)
{
    private const string Unknown = "Twitch broadcast";
    private static readonly string[] Days = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];
    private static readonly string[] Months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
    private static readonly int[] HeatHours = [16, 17, 18, 19, 20, 21, 22, 23];

    /// <param name="TimeKnown">False for a day from the Creator Dashboard CSV (D28): its start time was never known.</param>
    private sealed record Row(Guid Id, string Title, string Category, DateTimeOffset StartsAt, int DurationMin, decimal? Avg, int? Peak, int? Followers, bool TimeKnown = true);

    /// <summary>The totals of streams that started in [from, to).</summary>
    public async Task<PeriodDto> PeriodAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Period(await RowsAsync(from, to, ct));

    public async Task<SummaryDto> SummaryAsync(string? range, CancellationToken ct)
    {
        var (from, to, days) = Range(range);
        var current = await RowsAsync(from, to, ct);
        var previous = await RowsAsync(from.AddDays(-days), from, ct);
        var measured = current.Where(r => r.Avg is not null).ToList();
        return new SummaryDto(
            Period(current),
            Period(previous),
            new SparklinesDto([.. measured.Select(r => r.Avg!.Value)], [.. measured.Select(r => r.Peak!.Value)], [.. measured.Select(r => r.Followers!.Value)], [.. current.Select(r => r.DurationMin)]));
    }

    public async Task<IReadOnlyList<StreamPointDto>> StreamsAsync(string? range, int? last, CancellationToken ct)
    {
        var zone = await ZoneAsync(ct);
        if (last is > 0)
        {
            var recent = (await RowsAsync(DateTimeOffset.MinValue, clock.GetUtcNow(), ct)).Where(r => r.Avg is not null).TakeLast(last.Value);
            return [.. recent.Select(r => Point(r, zone))];
        }

        var (from, to, days) = Range(range);
        var rows = (await RowsAsync(from, to, ct)).Where(r => r.Avg is not null).ToList();
        if (days < 365)
        {
            return [.. rows.Select(r => Point(r, zone))];
        }

        return
        [
            .. rows.GroupBy(r => WorkspaceTime.ToLocal(r.StartsAt, zone).Date is var d ? (d.Year, d.Month) : default)
                .OrderBy(g => g.Key)
                .Select(g => new StreamPointDto(
                    Months[g.Key.Month - 1],
                    $"{CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(g.Key.Month)} {g.Key.Year} · {g.Count()} streams",
                    Math.Round(g.Average(r => r.Avg!.Value), 1),
                    g.Max(r => r.Peak!.Value),
                    g.Sum(r => r.Followers!.Value),
                    null)),
        ];
    }

    /// <summary>D9: "Audience over the stream": viewers as % of that stream's peak every 15 minutes, last stream vs 30 days.</summary>
    public async Task<RetentionDto> RetentionAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var since = now.AddDays(-30);
        var streams = await db.Streams.AsNoTracking()
            .Where(s => s.DeletedAt == null && s.Status == BroadcastStatuses.Ended && s.StartsAt >= since && db.ViewerSamples.Any(v => v.StreamId == s.Id))
            .OrderBy(s => s.StartsAt)
            .Select(s => new { s.Id, s.Title, Start = s.ActualStartedAt ?? s.StartsAt })
            .ToListAsync(ct);
        if (streams.Count == 0)
        {
            return new RetentionDto(null, [], [], []);
        }

        var ids = streams.Select(s => s.Id).ToList();
        var samples = await db.ViewerSamples.AsNoTracking().Where(v => ids.Contains(v.StreamId)).ToListAsync(ct);
        int[] offsets = [.. Enumerable.Range(0, 13).Select(i => i * 15)];
        var curves = streams.Select(s =>
        {
            var start = s.Start.ToUniversalTime();
            var mine = samples.Where(v => v.StreamId == s.Id).ToDictionary(v => (int)Math.Round((v.SampledAt - start).TotalMinutes), v => v.ViewerCount);
            var peak = mine.Count == 0 ? 0 : mine.Values.Max();
            var curve = new List<decimal>();
            foreach (var m in offsets)
            {
                int? found = null;
                foreach (var d in new[] { 0, -1, 1, -2, 2 })
                {
                    if (mine.TryGetValue(m + d, out var v))
                    {
                        found = v;
                        break;
                    }
                }

                if (found is null || peak == 0)
                {
                    break;
                }

                curve.Add(Math.Round(100m * found.Value / peak, 1));
            }

            return curve;
        }).ToList();

        var last = curves[^1];
        var average = new List<decimal>();
        for (var i = 0; i < offsets.Length; i++)
        {
            var at = curves.Where(c => c.Count > i).Select(c => c[i]).ToList();
            if (at.Count == 0)
            {
                break;
            }

            average.Add(Math.Round(at.Average(), 1));
        }

        return new RetentionDto(streams[^1].Title, [.. offsets.Take(Math.Max(last.Count, average.Count))], last, average);
    }

    public async Task<IReadOnlyList<CategoryRowDto>> CategoriesAsync(string? range, CancellationToken ct)
    {
        var (from, to, _) = Range(range);
        return
        [
            .. (await RowsAsync(from, to, ct))
                .GroupBy(r => r.Category)
                .Select(g => new CategoryRowDto(
                    g.Key,
                    Math.Round(g.Sum(r => r.DurationMin) / 60m, 1),
                    g.Any(r => r.Avg is not null) ? Math.Round(g.Where(r => r.Avg is not null).Average(r => r.Avg!.Value), 1) : 0))
                .OrderByDescending(c => c.Hours)
                .Take(6),
        ];
    }

    public async Task<IReadOnlyList<GrowthPointDto>> GrowthAsync(int months, CancellationToken ct)
    {
        var (today, _) = WorkspaceTime.ToLocal(clock.GetUtcNow(), await ZoneAsync(ct));
        var since = new DateOnly(today.Year, today.Month, 1).AddMonths(-(Math.Clamp(months, 1, 24) - 1));
        var snapshots = await db.ChannelDailyStats.AsNoTracking().Where(d => d.Date >= since).OrderBy(d => d.Date).ToListAsync(ct);
        // Discord members arrive with Phase 7.
        return [.. snapshots.GroupBy(d => (d.Date.Year, d.Date.Month)).Select(g => new GrowthPointDto($"{g.Key.Year:D4}-{g.Key.Month:D2}", g.Last().FollowersTotal, null))];
    }

    public async Task<IReadOnlyList<BestStreamDto>> BestStreamsAsync(string? range, int limit, CancellationToken ct)
    {
        var (from, to, _) = Range(range);
        return
        [
            .. (await RowsAsync(from, to, ct)).Where(r => r.Avg is not null)
                .OrderByDescending(r => r.Avg).ThenByDescending(r => r.Peak)
                .Take(Math.Clamp(limit, 1, 20))
                .Select(r => new BestStreamDto(r.Id, r.Title, r.Category, r.StartsAt, r.Avg!.Value, r.Peak!.Value, r.DurationMin, r.Followers!.Value)),
        ];
    }

    /// <summary>D9: average viewers of your own streams by weekday × start hour (16–23 Amsterdam), 0–1 of the best cell.</summary>
    public async Task<IReadOnlyList<HeatCellDto>> HeatmapAsync(string? range, CancellationToken ct)
    {
        var zone = await ZoneAsync(ct);
        var (from, to, _) = Range(range);
        var byCell = (await RowsAsync(from, to, ct)).Where(r => r.Avg is not null && r.TimeKnown)
            .Select(r =>
            {
                var local = TimeZoneInfo.ConvertTime(r.StartsAt, TimeZoneInfo.FindSystemTimeZoneById(zone));
                return (Day: ((int)local.DayOfWeek + 6) % 7, local.Hour, Avg: r.Avg!.Value);
            })
            .GroupBy(x => (x.Day, x.Hour))
            .ToDictionary(g => g.Key, g => Math.Round(g.Average(x => x.Avg), 1));
        var best = byCell.Count == 0 ? 0 : byCell.Values.Max();
        return
        [
            .. Enumerable.Range(0, 7).SelectMany(d => HeatHours.Select(h =>
                byCell.TryGetValue((d, h), out var avg) && best > 0
                    ? new HeatCellDto(Days[d], h, Math.Round(avg / best, 2), avg)
                    : new HeatCellDto(Days[d], h, null, null))),
        ];
    }

    public async Task<string> ExportCsvAsync(string? range, CancellationToken ct)
    {
        var zone = await ZoneAsync(ct);
        var (from, to, _) = Range(range);
        var csv = new StringBuilder("Date,Start,Title,Category,Length (min),Average viewers,Peak viewers,Followers gained\r\n");
        foreach (var r in await RowsAsync(from, to, ct))
        {
            var (date, time) = WorkspaceTime.ToLocal(r.StartsAt, zone);
            csv.Append(CultureInfo.InvariantCulture, $"{date:yyyy-MM-dd},{time:HH\\:mm},{Quote(r.Title)},{Quote(r.Category)},{r.DurationMin},")
                .Append(CultureInfo.InvariantCulture, $"{r.Avg?.ToString("0.#", CultureInfo.InvariantCulture)},{r.Peak},{r.Followers}\r\n");
        }

        return csv.ToString();
    }

    private static string Quote(string value) => value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;

    private static PeriodDto Period(IReadOnlyList<Row> rows)
    {
        var measured = rows.Where(r => r.Avg is not null).ToList();
        return new PeriodDto(
            measured.Count == 0 ? 0 : Math.Round(measured.Average(r => r.Avg!.Value), 1),
            measured.Count == 0 ? 0 : measured.Max(r => r.Peak!.Value),
            measured.Sum(r => r.Followers!.Value),
            Math.Round(rows.Sum(r => r.DurationMin) / 60m, 1),
            rows.Count);
    }

    private static StreamPointDto Point(Row r, string zone)
    {
        var (date, _) = WorkspaceTime.ToLocal(r.StartsAt, zone);
        var label = $"{date.Day} {Months[date.Month - 1]}";
        return new StreamPointDto(label, $"{r.Title} · {date.DayOfWeek.ToString()[..3]} {label}", r.Avg!.Value, r.Peak!.Value, r.Followers!.Value, r.Id);
    }

    private (DateTimeOffset From, DateTimeOffset To, int Days) Range(string? range)
    {
        var days = range switch
        {
            "7d" => 7,
            "90d" => 90,
            "12m" => 365,
            _ => 30,
        };
        var now = clock.GetUtcNow();
        return (now.AddDays(-days), now, days);
    }

    private Task<string> ZoneAsync(CancellationToken ct) => db.Workspaces.Select(w => w.TimeZone).FirstAsync(ct);

    /// <summary>Ended streams in [from, to) with their stats (imported VODs may have none), oldest first.</summary>
    private async Task<List<Row>> RowsAsync(DateTimeOffset start, DateTimeOffset end, CancellationToken ct)
    {
        var rows = await (
            from s in db.Streams.AsNoTracking()
            where s.DeletedAt == null && s.Status == BroadcastStatuses.Ended && s.StartsAt >= start && s.StartsAt < end
            join st in db.StreamStats.AsNoTracking() on s.Id equals st.StreamId into stats
            from st in stats.DefaultIfEmpty()
            join c in db.Categories.AsNoTracking() on s.CategoryId equals c.Id into cats
            from c in cats.DefaultIfEmpty()
            orderby s.StartsAt
            select new { s.Id, s.Title, Category = c == null ? null : c.Name, s.StartsAt, s.DurationMin, Avg = st == null ? (decimal?)null : st.AvgViewers, Peak = st == null ? (int?)null : st.PeakViewers, Followers = st == null ? (int?)null : st.FollowersGained, TimeKnown = !(s.ActualStartedAt == null && s.TwitchStreamId != null && s.TwitchStreamId!.StartsWith(Broadcast.CsvKeyPrefix)) })
            .ToListAsync(ct);
        return [.. rows.Select(r => new Row(r.Id, r.Title, r.Category ?? Unknown, r.StartsAt, r.DurationMin, r.Avg, r.Peak, r.Followers, r.TimeKnown))];
    }
}
