using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Community;
using TroubleCouple.Domain.Integrations;

namespace TroubleCouple.Application.Community;

/// <summary>Finding or creating member rows, keyed per platform (a renamed Twitch user keeps their row).</summary>
public static class CommunityMembers
{
    /// <summary>The channel's own Twitch id; the channel is never a community member.</summary>
    public static Task<string?> BroadcasterIdAsync(IAppDbContext db, CancellationToken cancellationToken) =>
        db.Integrations.AsNoTracking().Where(i => i.Provider == Providers.Twitch).Select(i => i.ExternalAccountId).FirstOrDefaultAsync(cancellationToken);

    public static async Task<CommunityMember> TwitchAsync(IAppDbContext db, string userId, string? login, string? name, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var member = db.CommunityMembers.Local.FirstOrDefault(m => m.TwitchUserId == userId)
            ?? await db.CommunityMembers.FirstOrDefaultAsync(m => m.TwitchUserId == userId, cancellationToken);
        if (member is null)
        {
            member = CommunityMember.FromTwitch(userId, login ?? userId, name ?? login ?? userId, now);
            db.CommunityMembers.Add(member);
        }
        else if (!string.IsNullOrEmpty(login))
        {
            member.ApplyTwitch(login, name ?? login);
        }

        return member;
    }

    public static async Task<CommunityMember> DiscordAsync(IAppDbContext db, string userId, string username, DateTimeOffset? joinedAt, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var member = db.CommunityMembers.Local.FirstOrDefault(m => m.DiscordUserId == userId)
            ?? await db.CommunityMembers.FirstOrDefaultAsync(m => m.DiscordUserId == userId, cancellationToken);
        if (member is null)
        {
            member = CommunityMember.FromDiscord(userId, username, joinedAt, now);
            db.CommunityMembers.Add(member);
        }
        else
        {
            member.ApplyDiscord(username, joinedAt);
        }

        return member;
    }

    /// <summary>
    /// Runs <paramref name="work"/> (which ends with SaveChanges) and, when another job inserted the same member in the
    /// meantime (a unique key on twitch_user_id / discord_user_id), forgets the tracked changes and runs it once more:
    /// the second time it finds the row. Several jobs create members by platform id, so the find-then-insert window is real.
    /// </summary>
    public static async Task SaveRetryingConflictAsync(IAppDbContext db, Func<CancellationToken, Task> work, CancellationToken cancellationToken)
    {
        try
        {
            await work(cancellationToken);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            await work(cancellationToken);
        }
    }

    /// <summary>Adds an activity item once per source event (EventSub redelivers; the in-memory dedupe is lost on restart).</summary>
    public static async Task<bool> AddActivityAsync(IAppDbContext db, ActivityEvent activity, CancellationToken cancellationToken)
    {
        if (db.ActivityEvents.Local.Any(a => a.SourceEventId == activity.SourceEventId)
            || await db.ActivityEvents.AnyAsync(a => a.SourceEventId == activity.SourceEventId, cancellationToken))
        {
            return false;
        }

        db.ActivityEvents.Add(activity);
        return true;
    }
}
