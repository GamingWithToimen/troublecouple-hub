using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Domain.Outbox;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Domain.Users;

namespace TroubleCouple.Application.Notifications;

/// <summary>A notification as a Discord DM, delivered through the outbox (D33).</summary>
public static class NotificationDm
{
    public const string Type = "discord.notification.dm";

    /// <summary>At most this many notifications of one event type become DMs per window; the bell gets them all.</summary>
    public const int MaxPerWindow = 5;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    /// <summary>The one event that waits for the end of quiet hours; the others are dropped.</summary>
    private const string Waits = "integration_attention";

    public sealed record Payload(Guid UserId, string DiscordUserId, string Text, string EventType, DateTimeOffset? ExpiresAt = null);

    public static async Task QueueAsync(IAppDbContext db, Notification notification, IReadOnlyList<NotificationSpan> title, DateTimeOffset? expiresAt, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var p = await db.UserPreferences.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == notification.UserId, cancellationToken);
        if (p is null || p.DmRecipientIds.Count == 0
            || !await db.Integrations.AnyAsync(i => i.Provider == Providers.Discord && i.State == IntegrationStates.Connected, cancellationToken))
        {
            return;
        }

        var quietUntil = await QuietUntilAsync(db, p, now, cancellationToken);
        if (quietUntil is not null && notification.Type != Waits)
        {
            return;
        }

        var aggregate = $"dm:{notification.Type}";
        var since = now - Window;
        var recent = await db.OutboxMessages.Where(m => m.Type == Type && m.AggregateType == aggregate && m.CreatedAt > since).Select(m => m.AggregateId).Distinct().ToListAsync(cancellationToken);
        var pending = db.OutboxMessages.Local.Where(m => m.Type == Type && m.AggregateType == aggregate).Select(m => m.AggregateId);
        if (recent.Union(pending).Count() >= MaxPerWindow)
        {
            return;
        }

        var text = Markdown(title);
        foreach (var recipient in p.DmRecipientIds)
        {
            db.OutboxMessages.Add(OutboxMessage.Create(
                Type, aggregate, notification.Id, JsonSerializer.Serialize(new Payload(notification.UserId, recipient, text, notification.Type, expiresAt)), now, quietUntil - now));
        }
    }

    /// <summary>When the user's quiet hours end, or null outside them.</summary>
    private static async Task<DateTimeOffset?> QuietUntilAsync(IAppDbContext db, UserPreferences p, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!p.QuietHoursEnabled)
        {
            return null;
        }

        var zone = await db.Workspaces.AsNoTracking().Select(w => w.TimeZone).FirstAsync(cancellationToken);
        var (date, time) = WorkspaceTime.ToLocal(now, zone);
        return QuietHours.Contains(time, p.QuietHoursStart, p.QuietHoursEnd)
            ? WorkspaceTime.ToUtc(time < p.QuietHoursEnd ? date : date.AddDays(1), p.QuietHoursEnd, zone)
            : null;
    }

    /// <summary>Names and titles come from viewers: their own markdown is shown literally.</summary>
    private static string Markdown(IReadOnlyList<NotificationSpan> title)
    {
        var sb = new StringBuilder();
        foreach (var span in title)
        {
            var text = new StringBuilder();
            foreach (var c in span.Text)
            {
                _ = "\\*_~`|>[]()#".Contains(c, StringComparison.Ordinal) ? text.Append('\\').Append(c) : text.Append(c);
            }

            sb.Append(span.Bold ? $"**{text}**" : text.ToString());
        }

        return sb.Length <= 1900 ? sb.ToString() : sb.ToString(0, 1900);
    }

    public sealed class Handler(IAppDbContext db, IDiscordApi discord, TimeProvider clock) : IOutboxHandler
    {
        public string Type => NotificationDm.Type;

        public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
        {
            var payload = JsonSerializer.Deserialize<Payload>(message.Payload)!;
            var p = await db.UserPreferences.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == payload.UserId, cancellationToken);

            var now = clock.GetUtcNow();

            // Taken off the list, or too late to be true ("starts in 30 minutes"): drop it.
            if (p is null || !p.DmRecipientIds.Contains(payload.DiscordUserId) || payload.ExpiresAt <= now)
            {
                return;
            }

            // Retried into quiet hours.
            if (await QuietUntilAsync(db, p, now, cancellationToken) is { } until)
            {
                if (payload.EventType == Waits)
                {
                    throw new OutboxPostponedException(until, "Waiting for the end of quiet hours");
                }

                return;
            }

            await discord.SendDirectMessageAsync(payload.DiscordUserId, payload.Text, cancellationToken);
        }
    }
}
