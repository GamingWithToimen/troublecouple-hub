using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Common;
using TroubleCouple.Domain.Community;

namespace TroubleCouple.Application.Community;

public sealed record QueueItemDto(Guid Id, string Author, string Text, string Reason, DateTimeOffset HeldAt, Guid? MemberId);

public sealed record QueueCountDto(int Count);

public sealed record QueueDecisionDto(string Status);

/// <summary>
/// The AutoMod review queue (D11, Twitch only). Allow and Deny call Twitch directly instead of through the outbox: a hold
/// expires after about five minutes, so the answer is needed now. Texts are purged 30 days after resolution (D17).
/// </summary>
public sealed class ModerationQueueService(IAppDbContext db, ITwitchApi twitch, ILiveNotifier notifier, TimeProvider clock)
{
    public const string ExpiredMessage = "This message expired on Twitch. Twitch only holds messages for a few minutes.";
    public const int DenyTimeoutSec = 600;
    public static readonly TimeSpan KeepText = TimeSpan.FromDays(30);

    // One decision at a time, so a double click never reaches Twitch twice (single API host, ADR-001).
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public async Task<IReadOnlyList<QueueItemDto>> ListAsync(CancellationToken cancellationToken)
    {
        await ExpireAsync(cancellationToken);
        return await db.ModerationQueueItems.AsNoTracking().Where(i => i.Status == QueueStatuses.Pending).OrderBy(i => i.HeldAt)
            .Select(i => new QueueItemDto(i.Id, i.AuthorName, i.MessageText, i.Reason, i.HeldAt, i.MemberId)).ToListAsync(cancellationToken);
    }

    public async Task<QueueCountDto> CountAsync(CancellationToken cancellationToken)
    {
        await ExpireAsync(cancellationToken);
        return new QueueCountDto(await db.ModerationQueueItems.CountAsync(i => i.Status == QueueStatuses.Pending, cancellationToken));
    }

    public Task<QueueDecisionDto> AllowAsync(Guid id, Guid userId, CancellationToken cancellationToken) => DecideAsync(id, true, userId, cancellationToken);

    public Task<QueueDecisionDto> DenyAsync(Guid id, Guid userId, CancellationToken cancellationToken) => DecideAsync(id, false, userId, cancellationToken);

    private async Task<QueueDecisionDto> DecideAsync(Guid id, bool allow, Guid userId, CancellationToken cancellationToken)
    {
        await Gate.WaitAsync(cancellationToken);
        try
        {
            var item = await db.ModerationQueueItems.FirstOrDefaultAsync(i => i.Id == id, cancellationToken)
                ?? throw new NotFoundException("This message is no longer in the queue");
            var now = clock.GetUtcNow();
            if (item.IsExpired(now))
            {
                await ResolveAsync(item, QueueStatuses.Expired, null, now, cancellationToken);
            }

            if (item.Status == QueueStatuses.Expired)
            {
                throw new ConflictException(ExpiredMessage);
            }

            if (item.Status != QueueStatuses.Pending)
            {
                return new QueueDecisionDto(item.Status);
            }

            try
            {
                await twitch.ResolveAutoModAsync(item.ExternalMessageId, allow, cancellationToken);
            }
            catch (TwitchApiException e) when (e.Status == 400)
            {
                // Twitch no longer holds it (expired, or decided elsewhere a moment ago).
                await ResolveAsync(item, QueueStatuses.Expired, null, now, cancellationToken);
                throw new ConflictException(ExpiredMessage);
            }
            catch (TwitchApiException e)
            {
                throw new ConflictException($"Twitch refused: {e.Message}");
            }
            catch (TwitchNotConnectedException e)
            {
                throw new ConflictException(e.Message);
            }

            if (!allow)
            {
                await TimeOutAuthorAsync(item, userId, now, cancellationToken);
            }

            await ResolveAsync(item, allow ? QueueStatuses.Allowed : QueueStatuses.Denied, userId, now, cancellationToken);
            return new QueueDecisionDto(item.Status);
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>Deny also times the author out for 10 minutes; a failed timeout is logged but the message stays denied.</summary>
    private async Task TimeOutAuthorAsync(ModerationQueueItem item, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var reason = $"Held by AutoMod: {item.Reason}";
        string? error = null;
        if (item.AuthorTwitchUserId is { } author)
        {
            try
            {
                await twitch.BanAsync(author, DenyTimeoutSec, reason, cancellationToken);
            }
            catch (Exception e) when (e is TwitchApiException or TwitchNotConnectedException)
            {
                error = e.Message;
            }
        }
        else
        {
            error = "The author is not known";
        }

        db.ModerationActions.Add(ModerationAction.Record(
            item.MemberId, ModerationPlatforms.Twitch, ModerationActions.MessageDeny, DenyTimeoutSec, reason, userId, now,
            error is null ? ModerationResults.Succeeded : ModerationResults.Failed, error));
    }

    /// <summary>EventSub <c>automod.message.hold</c> (v2): one queue item per AutoMod message.</summary>
    public Task HoldAsync(JsonElement e, CancellationToken cancellationToken) =>
        CommunityMembers.SaveRetryingConflictAsync(db, ct => HoldOnceAsync(e, ct), cancellationToken);

    private async Task HoldOnceAsync(JsonElement e, CancellationToken cancellationToken)
    {
        var messageId = Text(e, "message_id");
        if (messageId is null || await db.ModerationQueueItems.AnyAsync(i => i.ExternalMessageId == messageId, cancellationToken))
        {
            return;
        }

        var now = clock.GetUtcNow();
        var heldAt = Text(e, "held_at") is { } s && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, out var t) ? t : now;
        var userId = Text(e, "user_id");
        var member = userId is null ? null : await CommunityMembers.TwitchAsync(db, userId, Text(e, "user_login"), Text(e, "user_name"), heldAt, cancellationToken);
        var text = e.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.Object ? Text(message, "text") ?? string.Empty : string.Empty;
        db.ModerationQueueItems.Add(ModerationQueueItem.Hold(
            messageId, member?.Id, Text(e, "user_name") ?? Text(e, "user_login") ?? "Someone", text.Length > 1000 ? text[..1000] : text, Reason(e), heldAt, userId));
        await Notifications.NotificationService.RaiseAsync(
            db, now,
            new("automod_held", "shield", [new("AutoMod held a message from ", false), new(Text(e, "user_name") ?? Text(e, "user_login") ?? "Someone", true)], "/community", $"hold:{messageId}"),
            cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await notifier.CommunityChangedAsync(cancellationToken);
    }

    /// <summary>EventSub <c>automod.message.update</c>: a decision made on Twitch (or the hold expired there).</summary>
    public async Task UpdateAsync(JsonElement e, CancellationToken cancellationToken)
    {
        var messageId = Text(e, "message_id");
        var item = messageId is null ? null : await db.ModerationQueueItems.FirstOrDefaultAsync(i => i.ExternalMessageId == messageId, cancellationToken);
        var status = Text(e, "status") switch
        {
            "approved" => QueueStatuses.Allowed,
            "denied" => QueueStatuses.Denied,
            "expired" => QueueStatuses.Expired,
            _ => null,
        };
        if (item is { Status: QueueStatuses.Pending } && status is not null)
        {
            await ResolveAsync(item, status, null, clock.GetUtcNow(), cancellationToken);
        }
    }

    /// <summary>Daily: pending holds past their lifetime become expired, and texts resolved 30+ days ago are erased (D17).</summary>
    public async Task PurgeAsync(CancellationToken cancellationToken)
    {
        await ExpireAsync(cancellationToken);
        var before = clock.GetUtcNow() - KeepText;
        await db.ModerationQueueItems.Where(i => i.ResolvedAt != null && i.ResolvedAt < before && i.MessageText != string.Empty)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.MessageText, string.Empty), cancellationToken);
    }

    private async Task ExpireAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var cutoff = now - ModerationQueueItem.HoldLifetime;
        var stale = await db.ModerationQueueItems.Where(i => i.Status == QueueStatuses.Pending && i.HeldAt < cutoff).ToListAsync(cancellationToken);
        if (stale.Count == 0)
        {
            return;
        }

        foreach (var item in stale)
        {
            item.Resolve(QueueStatuses.Expired, null, now);
        }

        await db.SaveChangesAsync(cancellationToken);
        await notifier.CommunityChangedAsync(cancellationToken);
    }

    private async Task ResolveAsync(ModerationQueueItem item, string status, Guid? userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        item.Resolve(status, userId, now);
        await db.SaveChangesAsync(cancellationToken);
        await notifier.CommunityChangedAsync(cancellationToken);
    }

    /// <summary>"Harassment, level 2" for an AutoMod category, "Blocked term" for the channel's own list.</summary>
    private static string Reason(JsonElement e)
    {
        if (Text(e, "reason") == "blocked_term")
        {
            return "Blocked term";
        }

        if (e.TryGetProperty("automod", out var automod) && automod.ValueKind == JsonValueKind.Object && Text(automod, "category") is { Length: > 0 } category)
        {
            var name = char.ToUpperInvariant(category[0]) + category[1..].Replace('_', ' ');
            return automod.TryGetProperty("level", out var level) && level.ValueKind == JsonValueKind.Number ? $"{name}, level {level.GetInt32()}" : name;
        }

        return "Held by AutoMod";
    }

    private static string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
