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
        foreach (var chatter in await twitch.GetChattersAsync(cancellationToken))
        {
            if (chatter.UserId == broadcaster)
            {
                continue;
            }

            var member = await CommunityMembers.TwitchAsync(db, chatter.UserId, chatter.Login, chatter.Name, now, cancellationToken);
            member.AddWatchMinutes(MinutesPerSample);
            member.Seen(now);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
