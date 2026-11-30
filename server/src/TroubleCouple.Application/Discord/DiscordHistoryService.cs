using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Discord;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Discord;

/// <summary>
/// Recounts messages per channel per workspace day from Discord's history, so messages sent while the hub was off or
/// restarting still count. The live counter only fills the gap until the next recount. Threads are not counted (as live).
/// </summary>
public sealed class DiscordHistoryService(IAppDbContext db, IDiscordApi discord, IDiscordGateway gateway, DiscordActivityTracker tracker, TimeProvider clock)
{
    public async Task RecountAsync(int days, CancellationToken cancellationToken)
    {
        var zone = await db.Workspaces.AsNoTracking().Select(w => w.TimeZone).FirstAsync(cancellationToken);
        var cutoff = clock.GetUtcNow();
        var today = WorkspaceTime.ToLocal(cutoff, zone).Date;
        var from = today.AddDays(1 - Math.Clamp(days, 1, 30));
        var start = WorkspaceTime.ToUtc(from, TimeOnly.MinValue, zone);
        var channels = await db.DiscordChannels.AsNoTracking().Where(c => c.Type != DiscordChannelTypes.Category).Select(c => c.ChannelId).ToListAsync(cancellationToken);

        // Messages before the cutoff come from the history; the live counter keeps counting what comes after it.
        var pending = tracker.TakeMessages(from, today, cutoff);
        try
        {
            await RecountTakenAsync();
        }
        catch
        {
            // Nothing was saved: the live counts go back, and the next recount tries again.
            tracker.RestoreMessages(pending);
            throw;
        }

        async Task RecountTakenAsync()
        {
            var stored = await db.DiscordChannelDailyStats.Where(s => s.Date >= from && s.Date <= today).ToListAsync(cancellationToken);
            // Live counts for a channel the hub does not list (yet) are kept as they are.
            var known = channels.ToHashSet();
            foreach (var ((day, channel), n) in pending.Where(p => !known.Contains(p.Key.Channel)))
            {
                Row(day, channel).Messages += n;
            }

            foreach (var channelId in channels)
            {
                IReadOnlyList<DateTimeOffset>? times = null;
                // Without Read Message History Discord answers an empty list, which is not "no messages": skip the history.
                if (gateway.CanReadHistory(channelId) != false)
                {
                    try
                    {
                        times = await discord.GetMessageTimesAsync(channelId, start, cancellationToken);
                    }
                    catch (Exception e) when (e is DiscordApiException or DiscordNotConnectedException or DiscordRateLimitedException)
                    {
                    }
                }

                if (times is null)
                {
                    // A channel TC Bot cannot read keeps what was counted live, including what was not saved yet.
                    foreach (var ((day, channel), n) in pending.Where(p => p.Key.Channel == channelId))
                    {
                        Row(day, channel).Messages += n;
                    }

                    continue;
                }

                var perDay = times.Where(t => t < cutoff).GroupBy(t => WorkspaceTime.ToLocal(t, zone).Date).ToDictionary(g => g.Key, g => g.Count());
                for (var day = from; day <= today; day = day.AddDays(1))
                {
                    var n = perDay.GetValueOrDefault(day);
                    var row = stored.FirstOrDefault(s => s.Date == day && s.ChannelId == channelId);
                    if (row is not null)
                    {
                        row.Messages = n;
                    }
                    else if (n > 0)
                    {
                        Row(day, channelId).Messages = n;
                    }
                }
            }

            var dailyRows = await db.DiscordDailyStats.Where(d => d.Date >= from && d.Date <= today).ToDictionaryAsync(d => d.Date, cancellationToken);
            for (var day = from; day <= today; day = day.AddDays(1))
            {
                var total = stored.Where(s => s.Date == day).Sum(s => s.Messages);
                if (!dailyRows.TryGetValue(day, out var daily))
                {
                    if (total == 0)
                    {
                        continue;
                    }

                    daily = new DiscordDailyStats { Date = day };
                    db.DiscordDailyStats.Add(daily);
                }

                daily.Messages = total;
            }

            await db.SaveChangesAsync(cancellationToken);

            DiscordChannelDailyStats Row(DateOnly day, string channelId)
            {
                var row = stored.FirstOrDefault(s => s.Date == day && s.ChannelId == channelId);
                if (row is null)
                {
                    row = new DiscordChannelDailyStats { Date = day, ChannelId = channelId };
                    db.DiscordChannelDailyStats.Add(row);
                    stored.Add(row);
                }

                return row;
            }
        }
    }
}
