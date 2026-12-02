using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Users;

namespace TroubleCouple.Application.Notifications;

public sealed record NotificationSpan(string Text, bool Bold);

/// <param name="DedupeKey">The same key never notifies a user twice (a redelivered event, a job that runs again).</param>
/// <param name="ExpiresAt">A DM that could not be delivered before this is dropped.</param>
public sealed record NotificationDraft(string Type, string Icon, IReadOnlyList<NotificationSpan> Title, string Link, string? DedupeKey, DateTimeOffset? ExpiresAt = null);

public sealed record NotificationDto(Guid Id, string Type, string Icon, IReadOnlyList<NotificationSpan> Title, string Link, DateTimeOffset CreatedAt, bool Unread);

public sealed record NotificationPageDto(IReadOnlyList<NotificationDto> Items, int Page, int TotalPages, int Unread);

/// <summary>The bell, and the only way to notify (Phase 10, ADR-016).</summary>
public sealed class NotificationService(IAppDbContext db, TimeProvider clock)
{
    public const int PageSize = 20;
    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    /// <summary>Adds a notification per user whose matrix wants it. Saves nothing: it lands or rolls back with the caller's change.</summary>
    public static async Task RaiseAsync(IAppDbContext db, DateTimeOffset now, NotificationDraft draft, CancellationToken cancellationToken)
    {
        var cells = await db.NotificationPreferences.AsNoTracking()
            .Where(p => p.EventType == draft.Type && p.Enabled && p.Channel != NotificationChannels.Email)
            .ToListAsync(cancellationToken);
        foreach (var user in cells.GroupBy(c => c.UserId))
        {
            if (draft.DedupeKey is { } key
                && (db.Notifications.Local.Any(n => n.UserId == user.Key && n.DedupeKey == key)
                    || await db.Notifications.AnyAsync(n => n.UserId == user.Key && n.DedupeKey == key, cancellationToken)))
            {
                continue;
            }

            var notification = Notification.Create(
                user.Key, draft.Type, draft.Icon, JsonSerializer.Serialize(draft.Title, Json), draft.Link, draft.DedupeKey,
                user.Any(c => c.Channel == NotificationChannels.InApp), now);
            db.Notifications.Add(notification);
            if (user.Any(c => c.Channel == NotificationChannels.DiscordDm))
            {
                await NotificationDm.QueueAsync(db, notification, draft.Title, draft.ExpiresAt, now, cancellationToken);
            }
        }
    }

    public async Task<NotificationPageDto> ListAsync(Guid userId, int page, CancellationToken cancellationToken)
    {
        var mine = db.Notifications.AsNoTracking().Where(n => n.UserId == userId && n.InApp);
        var total = await mine.CountAsync(cancellationToken);
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        page = Math.Clamp(page, 1, pages);
        var rows = await mine.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);
        return new NotificationPageDto(
            [.. rows.Select(n => new NotificationDto(n.Id, n.Type, n.Icon, JsonSerializer.Deserialize<List<NotificationSpan>>(n.TitleJson, Json)!, n.Link, n.CreatedAt, n.ReadAt is null))],
            page, pages, await mine.CountAsync(n => n.ReadAt == null, cancellationToken));
    }

    public Task ReadAllAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return db.Notifications.Where(n => n.UserId == userId && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), cancellationToken);
    }
}
