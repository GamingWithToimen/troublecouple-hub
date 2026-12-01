using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Discord;
using TroubleCouple.Domain.Discord;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Domain.Outbox;
using TroubleCouple.Domain.Sessions;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Sessions;

/// <summary>
/// The waitlist promotion DM and the reminder 30 minutes before start (integrations.md §2.5). Both go through the outbox;
/// a DM that Discord refuses (closed DMs) fails at once and is logged, never retried.
/// </summary>
public sealed class SessionNotifications(IAppDbContext db, TimeProvider clock)
{
    public const string DmType = "discord.session.dm";
    public const string ReminderType = "discord.session.reminder";
    public static readonly TimeSpan ReminderLead = TimeSpan.FromMinutes(30);

    public sealed record DmPayload(string DiscordUserId, Guid SessionId);

    /// <summary>Queues the promotion DM when the promoted player is a Discord member (a team member in the hub gets none).</summary>
    public static async Task QueuePromotionAsync(IAppDbContext db, GamingSession session, SessionParticipant? promoted, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (promoted?.MemberId is not { } memberId
            || !await db.Integrations.AnyAsync(i => i.Provider == Providers.Discord && i.State == IntegrationStates.Connected, cancellationToken)
            || await db.CommunityMembers.Where(m => m.Id == memberId).Select(m => m.DiscordUserId).FirstOrDefaultAsync(cancellationToken) is not { } discordUserId)
        {
            return;
        }

        db.OutboxMessages.Add(OutboxMessage.Create(DmType, DiscordSessionPost.Aggregate, session.Id, JsonSerializer.Serialize(new DmPayload(discordUserId, session.Id)), now));
    }

    /// <summary>Every minute: sessions starting within 30 minutes get their reminder queued, once.</summary>
    public async Task QueueRemindersAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var due = await db.GamingSessions
            .Where(s => s.Status == SessionStatuses.Scheduled && s.ReminderSentAt == null && s.StartsAt > now && s.StartsAt <= now + ReminderLead)
            .ToListAsync(cancellationToken);
        if (due.Count == 0)
        {
            return;
        }

        var connected = await db.Integrations.AnyAsync(i => i.Provider == Providers.Discord && i.State == IntegrationStates.Connected, cancellationToken);
        foreach (var s in due)
        {
            s.MarkReminded(now);
            if (connected)
            {
                db.OutboxMessages.Add(OutboxMessage.Create(ReminderType, DiscordSessionPost.Aggregate, s.Id, "{}", now));
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>"Sat 5 Dec at 21:00" in workspace time.</summary>
    public static string When(DateTimeOffset at, string zone)
    {
        var (date, time) = WorkspaceTime.ToLocal(at, zone);
        return $"{date.ToDateTime(TimeOnly.MinValue).ToString("ddd d MMM", CultureInfo.InvariantCulture)} at {time.ToString("HH:mm", CultureInfo.InvariantCulture)}";
    }
}

public sealed class SessionDmHandler(IAppDbContext db, IDiscordApi discord, TimeProvider clock) : IOutboxHandler
{
    public string Type => SessionNotifications.DmType;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var p = JsonSerializer.Deserialize<SessionNotifications.DmPayload>(message.Payload)!;
        if (await db.GamingSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == p.SessionId, cancellationToken) is not { } s
            || s.Status == SessionStatuses.Cancelled || s.StartsAt <= clock.GetUtcNow())
        {
            return;
        }

        // Still in? A player promoted and gone again before this ran gets no "You're in!" (review M6).
        var stillJoined = await db.SessionParticipants.AsNoTracking()
            .Where(x => x.SessionId == s.Id && x.Status == ParticipantStatuses.Joined)
            .Join(db.CommunityMembers, x => x.MemberId, m => m.Id, (x, m) => m.DiscordUserId)
            .AnyAsync(id => id == p.DiscordUserId, cancellationToken);
        if (!stillJoined)
        {
            return;
        }

        var zone = await db.Workspaces.AsNoTracking().Select(w => w.TimeZone).FirstAsync(cancellationToken);
        await discord.SendDirectMessageAsync(p.DiscordUserId, $"A slot opened in **{s.Title}** ({SessionNotifications.When(s.StartsAt, zone)}). You're in!", cancellationToken);
    }
}

public sealed class SessionReminderHandler(IAppDbContext db, IDiscordApi discord) : IOutboxHandler
{
    public string Type => SessionNotifications.ReminderType;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var settings = await db.DiscordNotificationSettings.AsNoTracking().SingleAsync(cancellationToken);
        if (settings.SessionChannelId is not { } channelId
            || await db.GamingSessions.AsNoTracking().Include(s => s.Participants).FirstOrDefaultAsync(s => s.Id == message.AggregateId, cancellationToken) is not { } s
            || s.Status == SessionStatuses.Cancelled || s.DiscordMessageId is null)
        {
            return;
        }

        var memberIds = s.Participants.Where(p => p.Status == ParticipantStatuses.Joined && p.MemberId != null).OrderBy(p => p.JoinedAt).Select(p => p.MemberId!.Value).ToList();
        var members = await db.CommunityMembers.AsNoTracking().Where(m => memberIds.Contains(m.Id) && m.DiscordUserId != null)
            .Select(m => new { m.Id, m.DiscordUserId }).ToListAsync(cancellationToken);
        var users = memberIds.Select(id => members.FirstOrDefault(m => m.Id == id)?.DiscordUserId).OfType<string>().ToList();
        if (users.Count == 0)
        {
            return;
        }

        var text = $"Starting in 30 minutes: **{s.Title}**. {string.Join(' ', users.Select(u => $"<@{u}>"))}";
        await DiscordConnection.GuardAsync(db, discord, () => discord.PostMessageAsync(
            channelId, new DiscordOutgoingMessage(text, null, DiscordMention.Users(users), Nonce: DiscordConnection.Nonce(message.Id), ReplyToMessageId: s.DiscordMessageId),
            cancellationToken), cancellationToken);
    }
}
