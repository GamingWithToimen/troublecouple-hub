using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Community;
using TroubleCouple.Application.Discord;
using TroubleCouple.Domain.Common;
using TroubleCouple.Domain.Sessions;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Sessions;

/// <summary>
/// The Join / Leave buttons on a session post (D15): the clicker is found or added as a Discord member, "Who can join" is
/// checked against their Discord roles, and Discord gets an ephemeral answer within its 3 seconds.
/// </summary>
public sealed class SessionInteractionHandler(IAppDbContext db, IDiscordApi discord, SessionService sessions, TimeProvider clock, ILogger<SessionInteractionHandler> logger)
{
    public const string Prefix = "session:";

    public async Task HandleAsync(ButtonPressed b, CancellationToken cancellationToken)
    {
        var parts = b.CustomId.Split(':');
        if (parts.Length != 3 || !Guid.TryParse(parts[1], out var sessionId) || parts[2] is not ("join" or "leave"))
        {
            return;
        }

        string answer;
        try
        {
            answer = await AnswerAsync(b, sessionId, parts[2] == "join", cancellationToken);
        }
        catch (DomainConflictException e)
        {
            answer = e.Message;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Every click gets an answer, or Discord shows "This interaction failed" (review M4).
            logger.LogError(e, "Answering a session button failed");
            answer = "Something went wrong. Try again in a moment.";
        }

        await discord.RespondToInteractionAsync(b.InteractionId, b.Token, answer, cancellationToken);
    }

    private async Task<string> AnswerAsync(ButtonPressed b, Guid sessionId, bool join, CancellationToken cancellationToken)
    {
        if (await db.GamingSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sessionId, cancellationToken) is not { } session)
        {
            return "This session no longer exists.";
        }

        var now = clock.GetUtcNow();
        if (session.Status == SessionStatuses.Cancelled)
        {
            return "This session was cancelled.";
        }

        if (session.StartsAt <= now)
        {
            return "This session already started.";
        }

        if (join && await RefusedAsync(session.Audience, b.RoleIds, cancellationToken) is { } refused)
        {
            return refused;
        }

        if (!join)
        {
            // Leave never adds anyone: a passer-by is simply not in the session (review M5).
            var known = await db.CommunityMembers.AsNoTracking().Where(m => m.DiscordUserId == b.UserId).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(cancellationToken);
            return known is { } leaver && (await sessions.LeaveCoreAsync(sessionId, leaver, null, cancellationToken)).Changed
                ? "You left the session."
                : "You weren't in this session.";
        }

        Guid memberId = Guid.Empty;
        await CommunityMembers.SaveRetryingConflictAsync(db, async ct =>
        {
            var member = await CommunityMembers.DiscordAsync(db, b.UserId, b.Username, null, now, ct);
            await db.SaveChangesAsync(ct);
            memberId = member.Id;
        }, cancellationToken);
        db.ChangeTracker.Clear();

        var r = await sessions.JoinCoreAsync(sessionId, memberId, null, ParticipantSources.Discord, cancellationToken);
        if (r.Status == ParticipantStatuses.Waitlisted)
        {
            return r.Changed ? $"Added to the waitlist, number {r.Position}. We'll DM you if a slot opens." : $"You're already on the waitlist, number {r.Position}.";
        }

        if (!r.Changed)
        {
            return "You're already in.";
        }

        var zone = await db.Workspaces.AsNoTracking().Select(w => w.TimeZone).FirstAsync(cancellationToken);
        return $"You're in. See you at {WorkspaceTime.ToLocal(session.StartsAt, zone).Time:HH\\:mm}!";
    }

    /// <summary>D15: Subscribers = a role whose plain name contains "subscriber"; VIPs and mods = "vip" or a name containing "mod".</summary>
    private async Task<string?> RefusedAsync(string audience, IReadOnlyList<string> roleIds, CancellationToken cancellationToken)
    {
        if (audience is not (SessionAudiences.Subscribers or SessionAudiences.VipsAndMods))
        {
            return null;
        }

        var names = (await db.DiscordRoles.AsNoTracking().Where(r => roleIds.Contains(r.RoleId)).Select(r => r.Name).ToListAsync(cancellationToken))
            .Select(DiscordRefreshService.Plain).ToList();
        return audience == SessionAudiences.Subscribers
            ? names.Any(n => n.Contains("subscriber", StringComparison.Ordinal)) ? null : "This session is for subscribers."
            : names.Any(n => n == "vip" || n.Contains("mod", StringComparison.Ordinal)) ? null : "This session is for VIPs and mods.";
    }
}
