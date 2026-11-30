using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Auditing;
using TroubleCouple.Domain.Discord;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Discord;

/// <summary>
/// What TC Bot does with a gateway event: count it, and when the team turned the tool on, delete shouting (D11),
/// lock joins during a raid, and welcome new members (D13). Handlers stay thin (integrations.md §2.6).
/// </summary>
public sealed class DiscordEventHandler(
    IAppDbContext db, IDiscordApi discord, DiscordActivityTracker tracker, ILiveNotifier notifier, Sessions.SessionInteractionHandler sessionButtons, TimeProvider clock)
{
    /// <summary>Roles whose members may shout (prototype: mods, VIPs, the streamers).</summary>
    public static readonly IReadOnlyList<string> CapsExemptRoles = ["Moderators", "VIP", "Streamers"];
    private const int MinLetters = 10;
    private const double CapsShare = 0.7;
    private static readonly TimeSpan RaidLock = TimeSpan.FromMinutes(10);

    public async Task HandleAsync(DiscordGatewayEvent e, CancellationToken cancellationToken)
    {
        // TC Bot may sit in other servers too (an earlier connect, a wrong pick): only the connected one counts (review I4).
        var connected = await db.Integrations.AsNoTracking().Where(i => i.Provider == Domain.Integrations.Providers.Discord).Select(i => i.ExternalAccountId).FirstOrDefaultAsync(cancellationToken);
        if (e.GuildId is not null && e.GuildId != connected)
        {
            return;
        }

        var zone = await tracker.TimeZoneAsync(clock.GetUtcNow(), () => db.Workspaces.AsNoTracking().Select(w => w.TimeZone).FirstAsync(cancellationToken));
        tracker.Record(e, WorkspaceTime.ToLocal(e.At, zone).Date);
        switch (e)
        {
            case MessageSeen m when !m.IsBot && !m.AuthorCanModerate && IsShouting(m.Content):
                await CapsFilterAsync(m, cancellationToken);
                break;
            case ButtonPressed b when b.CustomId.StartsWith(Sessions.SessionInteractionHandler.Prefix, StringComparison.Ordinal):
                await sessionButtons.HandleAsync(b, cancellationToken);
                break;
            case MemberJoined j:
                await AddMemberAsync(j, cancellationToken);
                await RaidProtectionAsync(cancellationToken);
                await WelcomeAsync(j, cancellationToken);
                break;
        }
    }

    /// <summary>D11: at least 10 letters, more than 70 % of them capitals.</summary>
    public static bool IsShouting(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        var letters = text.Where(char.IsLetter).ToList();
        return letters.Count >= MinLetters && letters.Count(char.IsUpper) > letters.Count * CapsShare;
    }

    private async Task CapsFilterAsync(MessageSeen m, CancellationToken cancellationToken)
    {
        var moderation = await db.DiscordModerationSettings.AsNoTracking().SingleAsync(cancellationToken);
        if (!moderation.CapsFilter)
        {
            return;
        }

        var roles = await db.DiscordRoles.AsNoTracking().ToListAsync(cancellationToken);
        var exempt = roles.Where(r => CapsExemptRoles.Any(n => DiscordRefreshService.Plain(n) == DiscordRefreshService.Plain(r.Name))).Select(r => r.RoleId).ToList();
        if (m.AuthorRoleIds.Any(exempt.Contains))
        {
            return;
        }

        await DiscordConnection.GuardAsync(db, discord, () => discord.DeleteMessageAsync(m.ChannelId, m.MessageId, cancellationToken), cancellationToken);
        tracker.Forget(m.At, m.ChannelId);
        // No message text in the log (D17), only where and whose.
        db.AuditLog.Add(AuditLogEntry.Record(null, "discord.caps_deleted", clock.GetUtcNow(), "discord_channel", m.ChannelId, JsonSerializer.Serialize(new { author = m.AuthorName })));
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task RaidProtectionAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (!tracker.IsRaid(now))
        {
            return;
        }

        var moderation = await db.DiscordModerationSettings.AsNoTracking().SingleAsync(cancellationToken);
        if (!moderation.RaidProtection || !tracker.TryStartRaidLock(now))
        {
            return;
        }

        var guildId = await DiscordConnectService.ConnectedGuildAsync(db, cancellationToken);
        await DiscordConnection.GuardAsync(db, discord, () => discord.PauseInvitesAsync(guildId, now + RaidLock, cancellationToken), cancellationToken);
        db.AuditLog.Add(AuditLogEntry.Record(null, "discord.raid_locked", now, "discord_guild", guildId));
        var log = await db.DiscordNotificationSettings.AsNoTracking().Select(s => s.LogChannelId).SingleAsync(cancellationToken);
        if (log is not null)
        {
            db.OutboxMessages.Add(DiscordPosts.Message(
                log, "Raid protection: more than 30 accounts joined within a minute. New joins are locked for 10 minutes.", DiscordMention.None, null, now));
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>A new Discord member is a community member (Discord-only until linked, D7) and community activity.</summary>
    private async Task AddMemberAsync(MemberJoined j, CancellationToken cancellationToken)
    {
        await Community.CommunityMembers.SaveRetryingConflictAsync(db, async ct =>
        {
            var member = await Community.CommunityMembers.DiscordAsync(db, j.UserId, j.Username ?? j.Name, j.At, j.At, ct);
            await Community.CommunityMembers.AddActivityAsync(
                db, Domain.Community.ActivityEvent.Create(Domain.Community.ActivityTypes.DiscordJoin, member.Id, j.Name, null, j.At, $"discord_join:{j.UserId}:{j.At.ToUnixTimeSeconds()}"), ct);
            await db.SaveChangesAsync(ct);
        }, cancellationToken);
        await notifier.CommunityChangedAsync(cancellationToken);
    }

    private async Task WelcomeAsync(MemberJoined j, CancellationToken cancellationToken)
    {
        if (tracker.RaidLockActive(clock.GetUtcNow()))
        {
            return; // no welcome flood during a raid
        }

        var on = await db.DiscordBotModules.AsNoTracking().Select(m => m.WelcomeMessages).SingleAsync(cancellationToken);
        var settings = await db.DiscordNotificationSettings.AsNoTracking().SingleAsync(cancellationToken);
        if (!on || settings.WelcomeChannelId is null)
        {
            return;
        }

        var text = DiscordTemplate.Render(settings.WelcomeTemplate, new Dictionary<string, string> { ["member"] = $"<@{j.UserId}>" });
        db.OutboxMessages.Add(DiscordPosts.Message(settings.WelcomeChannelId, text, DiscordMention.None, null, clock.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
    }
}
