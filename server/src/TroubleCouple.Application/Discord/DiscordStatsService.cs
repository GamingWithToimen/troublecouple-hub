using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Discord;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Discord;

/// <summary>Writes TC Bot's counters to the daily tables (every minute) and the member count of today.</summary>
public sealed class DiscordStatsService(IAppDbContext db, DiscordActivityTracker tracker, IDiscordGateway gateway, TimeProvider clock)
{
    public async Task FlushAsync(CancellationToken cancellationToken)
    {
        var counters = tracker.TakeCounters();
        try
        {
            var zone = await db.Workspaces.AsNoTracking().Select(w => w.TimeZone).FirstAsync(cancellationToken);
            var today = WorkspaceTime.ToLocal(clock.GetUtcNow(), zone).Date;
            var members = await db.DiscordGuilds.AsNoTracking().Select(g => (int?)g.MemberCount).FirstOrDefaultAsync(cancellationToken);
            var days = counters.MessagesPerChannel.Keys.Concat(counters.Joins.Keys).Concat(counters.Leaves.Keys).Concat(counters.AutomodBlocks.Keys).Append(today).Distinct().ToList();
            var rows = await db.DiscordDailyStats.Where(d => days.Contains(d.Date)).ToDictionaryAsync(d => d.Date, cancellationToken);
            foreach (var day in days)
            {
                if (!rows.TryGetValue(day, out var row))
                {
                    row = new DiscordDailyStats { Date = day };
                    db.DiscordDailyStats.Add(row);
                }

                var channels = counters.MessagesPerChannel.GetValueOrDefault(day);
                row.Messages += channels?.Values.Sum() ?? 0;
                row.Joins += counters.Joins.GetValueOrDefault(day);
                row.Leaves += counters.Leaves.GetValueOrDefault(day);
                row.AutomodBlocks += counters.AutomodBlocks.GetValueOrDefault(day);
                if (day == today && members is { } count)
                {
                    row.MemberCount = count;
                }

                foreach (var (channelId, n) in channels ?? new Dictionary<string, int>())
                {
                    var channel = await db.DiscordChannelDailyStats.SingleOrDefaultAsync(c => c.Date == day && c.ChannelId == channelId, cancellationToken);
                    if (channel is null)
                    {
                        db.DiscordChannelDailyStats.Add(new DiscordChannelDailyStats { Date = day, ChannelId = channelId, Messages = n });
                    }
                    else
                    {
                        channel.Messages += n;
                    }
                }
            }

            // Voice counts are live, not daily: keep them on the channel rows for the page.
            foreach (var (channelId, n) in tracker.VoiceCounts)
            {
                await db.DiscordChannels.Where(c => c.ChannelId == channelId).ExecuteUpdateAsync(s => s.SetProperty(c => c.VoiceMemberCount, n), cancellationToken);
            }

            if (gateway.RoleMemberCounts is { Count: > 0 } roleCounts && await db.DiscordRoles.AllAsync(r => r.MemberCount == 0, cancellationToken))
            {
                foreach (var role in await db.DiscordRoles.ToListAsync(cancellationToken))
                {
                    role.MemberCount = roleCounts.GetValueOrDefault(role.RoleId);
                }
            }

            await db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            tracker.Restore(counters);
            throw;
        }
    }
}
