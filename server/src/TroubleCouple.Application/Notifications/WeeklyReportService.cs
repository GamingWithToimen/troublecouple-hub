using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Analytics;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Notifications;

/// <summary>D34: on Monday from 09:00 workspace time, the previous Monday–Sunday. A week without streams sends nothing.</summary>
public sealed class WeeklyReportService(IAppDbContext db, AnalyticsService analytics)
{
    private static readonly TimeOnly SendAt = new(9, 0);

    public async Task RaiseAsync(DateTimeOffset now, string zone, CancellationToken cancellationToken)
    {
        var (today, time) = WorkspaceTime.ToLocal(now, zone);
        if (today.DayOfWeek != DayOfWeek.Monday || time < SendAt)
        {
            return;
        }

        var key = $"weekly:{today:yyyy-MM-dd}";
        if (await db.Notifications.AnyAsync(n => n.DedupeKey == key, cancellationToken))
        {
            return;
        }

        DateTimeOffset Midnight(int days) => WorkspaceTime.ToUtc(today.AddDays(days), TimeOnly.MinValue, zone);
        var week = await analytics.PeriodAsync(Midnight(-7), Midnight(0), cancellationToken);
        if (week.Streams == 0)
        {
            return;
        }

        var before = await analytics.PeriodAsync(Midnight(-14), Midnight(-7), cancellationToken);
        var rest = string.Create(CultureInfo.InvariantCulture, $", {week.HoursStreamed:0.#} h streamed, {week.FollowersGained} new follower{(week.FollowersGained == 1 ? "" : "s")}{Comparison(week.AvgViewers, before.AvgViewers)}");
        var viewers = week.AvgViewers.ToString("0.#", CultureInfo.InvariantCulture);
        await NotificationService.RaiseAsync(
            db, now, new NotificationDraft("weekly_report", "trend", [new("Last week: ", false), new($"{viewers} average viewers", true), new(rest, false)], "/analytics", key), cancellationToken);
    }

    private static string Comparison(decimal current, decimal before)
    {
        if (before == 0)
        {
            return string.Empty;
        }

        var percent = (int)Math.Round((current - before) / before * 100, MidpointRounding.AwayFromZero);
        return percent switch
        {
            0 => ". Average viewers the same as the week before.",
            > 0 => $". Average viewers up {percent}% on the week before.",
            _ => $". Average viewers down {-percent}% on the week before.",
        };
    }
}
