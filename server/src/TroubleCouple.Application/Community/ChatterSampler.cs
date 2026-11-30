using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Live;

namespace TroubleCouple.Application.Community;

/// <summary>Decision D7b: every 5 minutes while live, everyone in the chatter list gets 5 watch minutes.</summary>
public sealed class ChatterSampler(IAppDbContext db, ITwitchApi twitch, LiveTracker tracker, TimeProvider clock)
{
    public const int MinutesPerSample = 5;

    public async Task SampleAsync(CancellationToken cancellationToken)
    {
        if (tracker.Current is null)
        {
            return;
        }

        var now = clock.GetUtcNow();
        var broadcaster = await CommunityMembers.BroadcasterIdAsync(db, cancellationToken);
        var chatters = (await twitch.GetChattersAsync(cancellationToken)).Where(c => c.UserId != broadcaster).ToList();
        await CommunityMembers.SaveRetryingConflictAsync(db, async ct =>
        {
            // One query for everyone already known keeps the find-then-insert window short.
            var ids = chatters.Select(c => c.UserId).ToList();
            await db.CommunityMembers.Where(m => m.TwitchUserId != null && ids.Contains(m.TwitchUserId)).LoadAsync(ct);
            foreach (var chatter in chatters)
            {
                var member = await CommunityMembers.TwitchAsync(db, chatter.UserId, chatter.Login, chatter.Name, now, ct);
                member.AddWatchMinutes(MinutesPerSample);
                member.Seen(now);
            }

            await db.SaveChangesAsync(ct);
        }, cancellationToken);
    }
}
