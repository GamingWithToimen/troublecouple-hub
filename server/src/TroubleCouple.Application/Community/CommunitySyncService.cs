using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Community;
using TroubleCouple.Domain.Integrations;

namespace TroubleCouple.Application.Community;

public sealed record CommunitySyncResult(int Added, int Updated);

/// <summary>
/// Builds the member list from Twitch (followers, subscribers, VIPs, moderators, bans) and Discord (server members).
/// Runs every 15 minutes and at start; EventSub keeps it current in between.
/// </summary>
public sealed class CommunitySyncService(IAppDbContext db, ITwitchApi twitch, IDiscordApi discord, ILiveNotifier notifier, TimeProvider clock)
{
    public async Task<CommunitySyncResult> SyncAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var added = 0;
        var updated = 0;

        // Discord first and on its own: a Discord problem never stops the Twitch half.
        var guildId = await db.Integrations.AsNoTracking()
            .Where(i => i.Provider == Providers.Discord && i.State == IntegrationStates.Connected).Select(i => i.ExternalAccountId).FirstOrDefaultAsync(cancellationToken);
        if (guildId is not null && discord.IsConfigured)
        {
            try
            {
                var discordMembers = await discord.GetMembersAsync(guildId, cancellationToken);
                await CommunityMembers.SaveRetryingConflictAsync(db, async ct =>
                {
                    foreach (var m in discordMembers)
                    {
                        await CommunityMembers.DiscordAsync(db, m.UserId, m.Username, m.JoinedAt, now, ct);
                    }

                    // Whoever is no longer in the server's member list has left it.
                    var present = discordMembers.Select(m => m.UserId).ToList();
                    foreach (var gone in await db.CommunityMembers.Where(m => m.DiscordUserId != null && m.LeftDiscordAt == null && !present.Contains(m.DiscordUserId)).ToListAsync(ct))
                    {
                        gone.LeaveDiscord(now);
                    }

                    (added, updated) = Count();
                    await db.SaveChangesAsync(ct);
                }, cancellationToken);
            }
            catch (Exception e) when (e is DiscordApiException or DiscordNotConnectedException or DiscordRateLimitedException)
            {
                db.ChangeTracker.Clear();
            }
        }

        var followers = await twitch.GetFollowersAsync(cancellationToken);
        var subscribers = await twitch.GetSubscribersAsync(cancellationToken);
        var vips = await twitch.GetVipsAsync(cancellationToken);
        var moderators = await twitch.GetModeratorsAsync(cancellationToken);
        var banned = await twitch.GetBannedAsync(cancellationToken);
        var broadcaster = await CommunityMembers.BroadcasterIdAsync(db, cancellationToken);

        var (a, u) = (0, 0);
        await CommunityMembers.SaveRetryingConflictAsync(db, async cancellationToken =>
        {
            await db.CommunityMembers.Where(m => m.TwitchUserId != null).LoadAsync(cancellationToken);
            foreach (var (id, login, name) in followers.Select(f => (f.UserId, f.Login, f.Name))
                         .Concat(subscribers.Select(s => (s.UserId, s.Login, s.Name)))
                         .Concat(vips.Concat(moderators).Select(u => (u.UserId, u.Login, u.Name)))
                         .Concat(banned.Select(b => (b.UserId, b.Login, b.Name)))
                         .Where(u => u.UserId != broadcaster))
            {
                await CommunityMembers.TwitchAsync(db, id, login, name, now, cancellationToken);
            }

            var follows = followers.ToDictionary(f => f.UserId, f => f.FollowedAt);
            var subs = subscribers.ToDictionary(s => s.UserId, s => s.Tier);
            var vipIds = vips.Select(v => v.UserId).ToHashSet();
            var modIds = moderators.Select(v => v.UserId).ToHashSet();
            var bans = banned.ToDictionary(b => b.UserId, b => b.CreatedAt);
            foreach (var m in db.CommunityMembers.Local.Where(m => m.TwitchUserId is not null))
            {
                var id = m.TwitchUserId!;
                m.SetFollowed(follows.TryGetValue(id, out var at) ? at : null);
                m.SetSubscription(subs.ContainsKey(id), subs.GetValueOrDefault(id), 0);
                m.SetVip(vipIds.Contains(id));
                m.SetModerator(modIds.Contains(id));
                m.SetBanned(bans.ContainsKey(id), bans.TryGetValue(id, out var bannedAt) ? bannedAt : null);
            }

            (a, u) = Count();
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
        var result = new CommunitySyncResult(added + a, updated + u);
        if (result.Added + result.Updated > 0)
        {
            await notifier.CommunityChangedAsync(cancellationToken);
        }

        return result;
    }

    private (int Added, int Updated) Count()
    {
        db.ChangeTracker.DetectChanges();
        var entries = db.ChangeTracker.Entries<CommunityMember>().ToList();
        return (entries.Count(e => e.State == EntityState.Added), entries.Count(e => e.State == EntityState.Modified));
    }
}
