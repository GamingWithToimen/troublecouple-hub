using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Sessions;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Domain.Outbox;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Notifications;

/// <summary>Every minute: notifications that come from the clock or from stored states instead of from one event.</summary>
public sealed class NotificationJobService(IAppDbContext db, WeeklyReportService weekly, TimeProvider clock)
{
    public static readonly TimeSpan StreamLead = TimeSpan.FromMinutes(30);

    /// <summary>Failures from before this are old news, for example after the hub was off.</summary>
    public static readonly TimeSpan FailureWindow = TimeSpan.FromHours(1);

    /// <summary>database.md §6.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(90);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var zone = await db.Workspaces.AsNoTracking().Select(w => w.TimeZone).FirstAsync(cancellationToken);
        await StreamsAsync(now, cancellationToken);
        await AttentionAsync(now, WorkspaceTime.ToLocal(now, zone).Date, cancellationToken);
        await weekly.RaiseAsync(now, zone, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        var expired = now - Retention;
        await db.Notifications.Where(n => n.CreatedAt < expired).ExecuteDeleteAsync(cancellationToken);
    }

    private async Task StreamsAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var until = now + StreamLead;
        var soon = await db.Streams.AsNoTracking()
            .Where(s => s.DeletedAt == null && s.Status == BroadcastStatuses.Scheduled && s.StartsAt > now && s.StartsAt <= until)
            .Select(s => new { s.Id, s.Title, s.StartsAt })
            .ToListAsync(cancellationToken);
        foreach (var s in soon)
        {
            // A stream planned at the last minute is not 30 minutes away.
            var minutes = (int)Math.Ceiling((s.StartsAt - now).TotalMinutes);
            await NotificationService.RaiseAsync(
                db, now,
                new NotificationDraft(
                    "stream_starts_soon", "radio", [new(s.Title, true), new($" starts in {minutes} minute{(minutes == 1 ? "" : "s")}", false)], $"/streams?stream={s.Id}",
                    string.Create(CultureInfo.InvariantCulture, $"soon:{s.Id}:{s.StartsAt.ToUnixTimeSeconds()}"), s.StartsAt),
                cancellationToken);
        }
    }

    private async Task AttentionAsync(DateTimeOffset now, DateOnly today, CancellationToken cancellationToken)
    {
        var broken = await db.Integrations.AsNoTracking().Where(i => i.State == IntegrationStates.Error).ToListAsync(cancellationToken);
        foreach (var i in broken)
        {
            await RaiseAttentionAsync(i.Provider, i.LastErrorMessage, $"attention:{i.Provider}:{i.LastErrorCode}:{today:yyyy-MM-dd}", now, cancellationToken);
        }

        // A DM that could not be delivered must not raise another DM (plan, review focus 2); a player's closed DMs are theirs to open.
        var since = now - FailureWindow;
        var gaveUp = await db.OutboxMessages.AsNoTracking()
            .Where(m => m.Status == OutboxStatuses.Failed && m.ProcessedAt >= since && m.Type != NotificationDm.Type && m.Type != SessionNotifications.DmType)
            .OrderBy(m => m.ProcessedAt)
            .Select(m => new { m.Type, m.LastError })
            .ToListAsync(cancellationToken);
        foreach (var m in gaveUp.DistinctBy(m => m.Type))
        {
            await RaiseAttentionAsync(m.Type.Split('.')[0], m.LastError, $"attention:{m.Type}:{today:yyyy-MM-dd}", now, cancellationToken);
        }
    }

    private Task RaiseAttentionAsync(string provider, string? reason, string key, DateTimeOffset now, CancellationToken cancellationToken) =>
        NotificationService.RaiseAsync(
            db, now,
            new NotificationDraft(
                "integration_attention", "warn",
                [new(Name(provider), true), new($" needs attention: {(string.IsNullOrWhiteSpace(reason) ? "check Settings" : reason)}", false)],
                "/settings/integrations", key),
            cancellationToken);

    private static string Name(string provider) => provider switch
    {
        Providers.Twitch => "Twitch",
        Providers.Discord => "Discord",
        Providers.YouTube => "YouTube",
        Providers.StreamElements => "StreamElements",
        _ => provider,
    };
}
