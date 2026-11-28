using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Analytics;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Analytics;

/// <summary>The channel at the end of a day (database.md §3.3): totals from Twitch, minutes from the hub's streams.</summary>
public sealed class DailySnapshotService(IAppDbContext db, ITwitchApi twitch)
{
    public async Task SnapshotAsync(DateOnly day, CancellationToken cancellationToken)
    {
        var followers = await twitch.GetFollowerTotalAsync(cancellationToken);
        var subscribers = await twitch.GetSubscriberTotalAsync(cancellationToken);
        var zone = await db.Workspaces.Select(w => w.TimeZone).FirstAsync(cancellationToken);
        var from = WorkspaceTime.ToUtc(day, TimeOnly.MinValue, zone);
        var to = WorkspaceTime.ToUtc(day.AddDays(1), TimeOnly.MinValue, zone);
        var minutes = await db.Streams
            .Where(s => s.DeletedAt == null && s.Status == BroadcastStatuses.Ended && s.StartsAt >= from && s.StartsAt < to)
            .SumAsync(s => s.DurationMin, cancellationToken);

        var previous = await db.ChannelDailyStats.AsNoTracking().Where(d => d.Date < day).OrderByDescending(d => d.Date).FirstOrDefaultAsync(cancellationToken);
        var existing = await db.ChannelDailyStats.FirstOrDefaultAsync(d => d.Date == day, cancellationToken);
        if (existing is not null)
        {
            db.ChannelDailyStats.Remove(existing);
            await db.SaveChangesAsync(cancellationToken);
        }

        db.ChannelDailyStats.Add(ChannelDailyStats.Snapshot(day, followers, subscribers, previous, minutes));
        await db.SaveChangesAsync(cancellationToken);
    }
}
