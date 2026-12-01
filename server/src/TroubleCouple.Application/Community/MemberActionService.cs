using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Common;
using TroubleCouple.Application.Discord;
using TroubleCouple.Domain.Common;
using TroubleCouple.Domain.Community;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Domain.Outbox;

namespace TroubleCouple.Application.Community;

public sealed record TimeoutRequest(int? DurationSec, string? Reason);

public sealed record BanRequest(string? Reason);

/// <summary><paramref name="DiscordUserId"/> lets a stale picker learn who holds the account when its row was merged away.</summary>
public sealed record LinkRequest(Guid DiscordMemberId, string? DiscordUserId = null);

/// <summary><paramref name="Discord"/>: a Discord half was queued, so the toast says "Applied on Twitch and Discord."</summary>
public sealed record MemberActionResult(MemberDetailDto Member, bool Discord);

public sealed record DiscordPickDto(Guid Id, string Name, DateTimeOffset? JoinedAt);

/// <summary>
/// VIP, timeout, ban and unban. Twitch is called directly (the team waits for the answer, ADR-014); the Discord half of a
/// linked member goes through the outbox, best effort, so a Discord problem never undoes or blocks the Twitch action.
/// </summary>
public sealed class MemberActionService(IAppDbContext db, ITwitchApi twitch, MemberService members, ILiveNotifier notifier, TimeProvider clock)
{
    public const int DefaultTimeoutSec = 600;
    public const int MaxTimeoutSec = 1_209_600;
    public const int MaxReason = 200;

    public Task<MemberActionResult> VipAsync(Guid id, bool add, Guid userId, CancellationToken cancellationToken) =>
        ActAsync(id, add ? ModerationActions.VipAdd : ModerationActions.VipRemove, null, null, userId,
            (m, ct) => add ? twitch.AddVipAsync(m.TwitchUserId!, ct) : twitch.RemoveVipAsync(m.TwitchUserId!, ct), m => m.SetVip(add), cancellationToken);

    public Task<MemberActionResult> TimeoutAsync(Guid id, TimeoutRequest request, Guid userId, CancellationToken cancellationToken)
    {
        var duration = request.DurationSec ?? DefaultTimeoutSec;
        if (duration is < 1 or > MaxTimeoutSec)
        {
            throw new DomainValidationException("durationSec", "Pick a timeout between 1 second and 2 weeks");
        }

        var reason = Reason(request.Reason, required: false);
        return ActAsync(id, ModerationActions.Timeout, duration, reason, userId, (m, ct) => twitch.BanAsync(m.TwitchUserId!, duration, reason ?? string.Empty, ct), null, cancellationToken);
    }

    public Task<MemberActionResult> BanAsync(Guid id, BanRequest request, Guid userId, CancellationToken cancellationToken)
    {
        var reason = Reason(request.Reason, required: true)!;
        return ActAsync(id, ModerationActions.Ban, null, reason, userId, (m, ct) => twitch.BanAsync(m.TwitchUserId!, null, reason, ct), m => m.SetBanned(true, clock.GetUtcNow()), cancellationToken);
    }

    public Task<MemberActionResult> UnbanAsync(Guid id, Guid userId, CancellationToken cancellationToken) =>
        ActAsync(id, ModerationActions.Unban, null, null, userId, (m, ct) => twitch.UnbanAsync(m.TwitchUserId!, ct), m => m.SetBanned(false, null), cancellationToken);

    private async Task<MemberActionResult> ActAsync(
        Guid id, string action, int? durationSec, string? reason, Guid userId, Func<CommunityMember, CancellationToken, Task> onTwitch, Action<CommunityMember>? apply,
        CancellationToken cancellationToken)
    {
        var member = await db.CommunityMembers.FirstOrDefaultAsync(m => m.Id == id, cancellationToken) ?? throw new NotFoundException("This member no longer exists");
        var now = clock.GetUtcNow();
        var discordConnected = member.DiscordUserId is not null && await db.Integrations.AnyAsync(
            i => i.Provider == Providers.Discord && i.State == IntegrationStates.Connected, cancellationToken);
        if (member.TwitchUserId is null && !discordConnected)
        {
            throw new ConflictException("Discord is not connected. Connect it in Settings to act on Discord members.");
        }

        if (member.TwitchUserId is not null)
        {
            try
            {
                await onTwitch(member, cancellationToken);
            }
            catch (Exception e) when (e is TwitchApiException or TwitchNotConnectedException)
            {
                // Review Focus 2: logged as failed, nothing else changes.
                db.ModerationActions.Add(ModerationAction.Record(member.Id, ModerationPlatforms.Twitch, action, durationSec, reason, userId, now, ModerationResults.Failed, e.Message));
                await db.SaveChangesAsync(cancellationToken);
                throw new ConflictException(e is TwitchApiException ? $"Twitch refused: {e.Message}" : e.Message);
            }

            db.ModerationActions.Add(ModerationAction.Record(member.Id, ModerationPlatforms.Twitch, action, durationSec, reason, userId, now, ModerationResults.Succeeded));
        }

        // A Discord-only member's role changes when Discord confirms it (DiscordMemberActionHandler), never before.
        if (member.TwitchUserId is not null)
        {
            apply?.Invoke(member);
        }

        if (discordConnected)
        {
            // A Discord-only member's action is logged by the handler with Discord's answer; a linked member's Twitch row covers it.
            db.OutboxMessages.Add(OutboxMessage.Create(DiscordMemberActionHandler.Type, "community_member", member.Id, DiscordPosts.Write(
                new DiscordMemberActionPayload(member.DiscordUserId!, action, durationSec, reason, member.Id, Log: member.TwitchUserId is null, userId)), now));
        }

        await db.SaveChangesAsync(cancellationToken);
        await notifier.CommunityChangedAsync(cancellationToken);
        return new MemberActionResult(await members.GetAsync(id, cancellationToken), discordConnected);
    }

    /// <summary>Decision D7: merges a Discord-only row into this Twitch member; its activity, notes and history move along.</summary>
    public async Task<MemberActionResult> LinkAsync(Guid id, LinkRequest request, CancellationToken cancellationToken)
    {
        var member = await db.CommunityMembers.FirstOrDefaultAsync(m => m.Id == id, cancellationToken) ?? throw new NotFoundException("This member no longer exists");
        var discord = await db.CommunityMembers.FirstOrDefaultAsync(m => m.Id == request.DiscordMemberId, cancellationToken);
        if (discord is null)
        {
            var holder = request.DiscordUserId is null ? null
                : await db.CommunityMembers.AsNoTracking().FirstOrDefaultAsync(m => m.DiscordUserId == request.DiscordUserId, cancellationToken);
            throw holder is not null ? new ConflictException($"This Discord account is already linked to {holder.Name}.") : new NotFoundException("This Discord member no longer exists");
        }

        if (discord.DiscordUserId is null)
        {
            throw new ConflictException("Pick a Discord member.");
        }

        if (discord.TwitchUserId is not null)
        {
            throw new ConflictException($"This Discord account is already linked to {discord.Name}.");
        }

        if (member.TwitchUserId is null || member.DiscordUserId is not null)
        {
            throw new ConflictException(member.TwitchUserId is null ? "Only a Twitch member can be linked." : $"{member.Name} is already linked to Discord.");
        }

        // Everything lands together or not at all (a half-done link would scatter notes across rows).
        await using var transaction = await db.BeginTransactionAsync(cancellationToken);
        await db.ActivityEvents.Where(a => a.MemberId == discord.Id).ExecuteUpdateAsync(s => s.SetProperty(a => a.MemberId, member.Id), cancellationToken);
        await db.MemberNotes.Where(n => n.MemberId == discord.Id).ExecuteUpdateAsync(s => s.SetProperty(n => n.MemberId, member.Id), cancellationToken);
        await db.ModerationActions.Where(a => a.MemberId == discord.Id).ExecuteUpdateAsync(s => s.SetProperty(a => a.MemberId, member.Id), cancellationToken);
        await db.ModerationQueueItems.Where(i => i.MemberId == discord.Id).ExecuteUpdateAsync(s => s.SetProperty(i => i.MemberId, member.Id), cancellationToken);

        // The unique Discord id must leave the old row before it lands on the new one.
        db.CommunityMembers.Remove(discord);
        await db.SaveChangesAsync(cancellationToken);
        member.LinkDiscord(discord, LinkSources.Manual);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await notifier.CommunityChangedAsync(cancellationToken);
        return new MemberActionResult(await members.GetAsync(id, cancellationToken), false);
    }

    public async Task<MemberActionResult> UnlinkAsync(Guid id, CancellationToken cancellationToken)
    {
        var member = await db.CommunityMembers.FirstOrDefaultAsync(m => m.Id == id, cancellationToken) ?? throw new NotFoundException("This member no longer exists");
        if (!member.IsLinked)
        {
            throw new ConflictException("This member is not linked.");
        }

        await using var transaction = await db.BeginTransactionAsync(cancellationToken);
        var discord = member.UnlinkDiscord(clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        db.CommunityMembers.Add(discord);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await notifier.CommunityChangedAsync(cancellationToken);
        return new MemberActionResult(await members.GetAsync(id, cancellationToken), false);
    }

    /// <summary>The link picker: Discord-only members, matching the search.</summary>
    public async Task<IReadOnlyList<DiscordPickDto>> DiscordOnlyAsync(string? q, CancellationToken cancellationToken)
    {
        var query = db.CommunityMembers.AsNoTracking().Where(m => m.TwitchUserId == null && m.DiscordUserId != null && m.LeftDiscordAt == null);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = MemberService.LikePattern(q);
            query = query.Where(m => EF.Functions.Like(m.DiscordUsername!.ToLower(), pattern, "\\"));
        }

        return await query.OrderBy(m => m.DiscordUsername).Take(20).Select(m => new DiscordPickDto(m.Id, m.DiscordUsername!, m.JoinedDiscordAt)).ToListAsync(cancellationToken);
    }

    private static string? Reason(string? value, bool required)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            return required ? throw new DomainValidationException("reason", "Give a reason for the ban") : null;
        }

        return trimmed.Length > MaxReason ? throw new DomainValidationException("reason", "Keep the reason under 200 characters") : trimmed;
    }
}

public sealed record DiscordMemberActionPayload(string DiscordUserId, string Action, int? DurationSec, string? Reason, Guid MemberId, bool Log, Guid? UserId);

/// <summary>The Discord half of a member action (<c>discord.member.action</c>): timeout, ban, unban and the VIP role.</summary>
public sealed class DiscordMemberActionHandler(IAppDbContext db, IDiscordApi discord, ILiveNotifier notifier, TimeProvider clock) : IOutboxHandler
{
    public const string Type = "discord.member.action";

    string IOutboxHandler.Type => Type;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        string guildId;
        try
        {
            guildId = await DiscordConnectService.ConnectedGuildAsync(db, cancellationToken);
        }
        catch (ConflictException)
        {
            return; // disconnected meanwhile
        }

        var p = DiscordPosts.ReadAs<DiscordMemberActionPayload>(message);
        var now = clock.GetUtcNow();
        var noVipRole = false;
        await DiscordConnection.GuardAsync(db, discord, async () =>
        {
            switch (p.Action)
            {
                case ModerationActions.Timeout:
                    // Discord allows at most 28 days; the hub allows at most 2 weeks.
                    await discord.TimeoutMemberAsync(guildId, p.DiscordUserId, now.AddSeconds(p.DurationSec ?? MemberActionService.DefaultTimeoutSec), cancellationToken);
                    break;
                case ModerationActions.Ban:
                    await discord.BanMemberAsync(guildId, p.DiscordUserId, p.Reason, cancellationToken);
                    break;
                case ModerationActions.Unban:
                    await discord.UnbanMemberAsync(guildId, p.DiscordUserId, cancellationToken);
                    break;
                case ModerationActions.VipAdd or ModerationActions.VipRemove:
                    var roles = await db.DiscordRoles.AsNoTracking().ToListAsync(cancellationToken);
                    if (roles.FirstOrDefault(r => DiscordRefreshService.Plain(r.Name) == "vip")?.RoleId is not { } role)
                    {
                        noVipRole = true; // the server has no VIP role
                        return;
                    }

                    await (p.Action == ModerationActions.VipAdd
                        ? discord.AddMemberRoleAsync(guildId, p.DiscordUserId, role, cancellationToken)
                        : discord.RemoveMemberRoleAsync(guildId, p.DiscordUserId, role, cancellationToken));
                    break;
            }
        }, cancellationToken);

        if (!p.Log)
        {
            return;
        }

        // A Discord-only member: Discord's answer is the only one, so the hub's role follows it.
        if (noVipRole)
        {
            db.ModerationActions.Add(ModerationAction.Record(p.MemberId, ModerationPlatforms.Discord, p.Action, p.DurationSec, p.Reason, p.UserId, now, ModerationResults.Failed, "This Discord server has no VIP role."));
        }
        else
        {
            var member = await db.CommunityMembers.FirstOrDefaultAsync(m => m.Id == p.MemberId, cancellationToken);
            switch (p.Action)
            {
                case ModerationActions.Ban:
                    member?.SetBanned(true, now);
                    break;
                case ModerationActions.Unban:
                    member?.SetBanned(false, null);
                    break;
                case ModerationActions.VipAdd or ModerationActions.VipRemove:
                    member?.SetVip(p.Action == ModerationActions.VipAdd);
                    break;
            }

            db.ModerationActions.Add(ModerationAction.Record(p.MemberId, ModerationPlatforms.Discord, p.Action, p.DurationSec, p.Reason, p.UserId, now, ModerationResults.Succeeded));
        }

        await db.SaveChangesAsync(cancellationToken);
        await notifier.CommunityChangedAsync(cancellationToken);
    }

    public async Task OnFailedAsync(OutboxMessage message, string error, CancellationToken cancellationToken)
    {
        var p = DiscordPosts.ReadAs<DiscordMemberActionPayload>(message);
        if (p.Log)
        {
            db.ModerationActions.Add(ModerationAction.Record(p.MemberId, ModerationPlatforms.Discord, p.Action, p.DurationSec, p.Reason, p.UserId, clock.GetUtcNow(), ModerationResults.Failed, error));
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
