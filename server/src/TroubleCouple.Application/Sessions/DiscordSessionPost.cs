using System.Globalization;
using System.Text;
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
/// The session post in the session channel (default #looking-for-group) with Join / Leave buttons. One pending message
/// per session: the handler always renders the current state, so changes made meanwhile are merged.
/// </summary>
public static class DiscordSessionPost
{
    public const string Type = "discord.session.post";
    public const string Aggregate = "gaming_session";

    public static async Task QueueAsync(IAppDbContext db, Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!await db.Integrations.AnyAsync(i => i.Provider == Providers.Discord && i.State == IntegrationStates.Connected, cancellationToken))
        {
            return;
        }

        var pending = db.OutboxMessages.Local.Any(m => m.Type == Type && m.AggregateId == sessionId && m.Status == OutboxStatuses.Pending)
            || await db.OutboxMessages.AnyAsync(m => m.Type == Type && m.AggregateId == sessionId && m.Status == OutboxStatuses.Pending, cancellationToken);
        if (!pending)
        {
            db.OutboxMessages.Add(OutboxMessage.Create(Type, Aggregate, sessionId, "{}", now));
        }
    }

    public static string JoinId(Guid sessionId) => $"session:{sessionId}:join";

    public static string LeaveId(Guid sessionId) => $"session:{sessionId}:leave";

    /// <summary>"Lethal Company · Sat 5 Dec at 21:00 · PC", the voice line, the notes and the player count.</summary>
    public static DiscordOutgoingMessage Render(GamingSession s, string game, string? voice, string zone, string? nonce)
    {
        var (date, time) = WorkspaceTime.ToLocal(s.StartsAt, zone);
        var day = date.ToDateTime(TimeOnly.MinValue).ToString("ddd d MMM", CultureInfo.InvariantCulture);
        var text = new StringBuilder($"{game} · {day} at {time.ToString("HH:mm", CultureInfo.InvariantCulture)} · {SessionPlatforms.Label(s.Platform)}");
        if (voice is not null)
        {
            text.Append($"\nVoice: #{voice}");
        }

        if (s.Notes is not null)
        {
            text.Append($"\n\n{s.Notes}");
        }

        text.Append($"\n\n**{s.JoinedCount}/{s.MaxPlayers} players**");
        if (s.WaitingCount > 0)
        {
            text.Append($" · {s.WaitingCount} waiting");
        }

        var cancelled = s.Status == SessionStatuses.Cancelled;
        IReadOnlyList<DiscordButton> buttons = cancelled
            ? []
            : [new DiscordButton(JoinId(s.Id), "Join", true), new DiscordButton(LeaveId(s.Id), "Leave", false)];
        return new DiscordOutgoingMessage(
            string.Empty, new DiscordEmbed(cancelled ? $"Cancelled: {s.Title}" : s.Title, text.ToString(), null, null), DiscordMention.Parse(DiscordMention.None),
            Nonce: nonce, Buttons: buttons);
    }
}

public sealed class DiscordSessionPostHandler(IAppDbContext db, IDiscordApi discord) : IOutboxHandler
{
    public string Type => DiscordSessionPost.Type;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var settings = await db.DiscordNotificationSettings.AsNoTracking().SingleAsync(cancellationToken);
        if (settings.SessionChannelId is not { } channelId
            || message.AggregateId is not { } id
            || await db.GamingSessions.Include(s => s.Participants).FirstOrDefaultAsync(s => s.Id == id, cancellationToken) is not { } session)
        {
            return;
        }

        // A cancelled session that was never posted needs no post.
        if (session.Status == SessionStatuses.Cancelled && session.DiscordMessageId is null)
        {
            return;
        }

        var game = await db.Categories.AsNoTracking().Where(c => c.Id == session.CategoryId).Select(c => c.Name).FirstOrDefaultAsync(cancellationToken) ?? "Game";
        var voice = session.VoiceChannelId is null ? null
            : await db.DiscordChannels.AsNoTracking().Where(c => c.ChannelId == session.VoiceChannelId).Select(c => c.Name).FirstOrDefaultAsync(cancellationToken);
        var zone = await db.Workspaces.AsNoTracking().Select(w => w.TimeZone).FirstAsync(cancellationToken);
        var outgoing = DiscordSessionPost.Render(session, game, voice, zone, DiscordConnection.Nonce(message.Id));
        await DiscordConnection.GuardAsync(db, discord, async () =>
        {
            if (session.DiscordMessageId is { } messageId)
            {
                try
                {
                    await discord.EditMessageAsync(channelId, messageId, outgoing, cancellationToken);
                    return;
                }
                catch (DiscordApiException e) when (e.Status == 404)
                {
                    // Someone deleted the post: start a new one (not for a cancelled session).
                    if (session.Status == SessionStatuses.Cancelled)
                    {
                        return;
                    }
                }
            }

            session.SetDiscordMessage(await discord.PostMessageAsync(channelId, outgoing, cancellationToken));
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
    }
}
