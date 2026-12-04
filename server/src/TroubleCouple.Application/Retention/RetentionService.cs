using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Notifications;
using TroubleCouple.Domain.Community;

namespace TroubleCouple.Application.Retention;

public sealed record RetentionResult(int Samples, int HeldTexts, int Activity, int Audit, int Notifications, int Streams);

/// <summary>
/// The retention table in database.md §6 (decision D17), run once a day by <c>RetentionJobs</c>. Only data past its
/// limit goes: a held message that is still pending keeps its text, a stream deleted less than 24 hours ago stays.
/// </summary>
public sealed class RetentionService(IAppDbContext db, TimeProvider clock)
{
    public static readonly TimeSpan HeldTextAfterResolution = TimeSpan.FromDays(30);
    public static readonly TimeSpan DeletedStreams = TimeSpan.FromHours(24);

    public async Task<RetentionResult> RunAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var samplesBefore = now.AddMonths(-13);
        var twoYearsAgo = now.AddMonths(-24);
        var textsBefore = now - HeldTextAfterResolution;
        var notificationsBefore = now - NotificationJobService.Retention;
        var streamsBefore = now - DeletedStreams;

        var samples = await db.ViewerSamples.Where(v => v.SampledAt < samplesBefore).ExecuteDeleteAsync(ct);
        var texts = await db.ModerationQueueItems
            .Where(m => m.Status != QueueStatuses.Pending && m.ResolvedAt < textsBefore && m.MessageText != string.Empty)
            .ExecuteUpdateAsync(u => u.SetProperty(m => m.MessageText, string.Empty), ct);
        var activity = await db.ActivityEvents.Where(a => a.OccurredAt < twoYearsAgo).ExecuteDeleteAsync(ct);
        var audit = await db.AuditLog.Where(a => a.OccurredAt < twoYearsAgo).ExecuteDeleteAsync(ct);
        var notifications = await db.Notifications.Where(n => n.CreatedAt < notificationsBefore).ExecuteDeleteAsync(ct);
        var streams = await db.Streams.Where(s => s.DeletedAt != null && s.DeletedAt < streamsBefore).ExecuteDeleteAsync(ct);

        return new RetentionResult(samples, texts, activity, audit, notifications, streams);
    }
}
