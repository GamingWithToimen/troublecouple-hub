using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Common;
using TroubleCouple.Domain.Auditing;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Streams;

public sealed record ImportResultDto(int Added, int Completed, int AlreadyKnown);

/// <summary>
/// "Import from Twitch" (decision D27): past broadcasts Twitch still keeps become ended streams. A broadcast that
/// belongs to a planned stream completes that stream instead (D10). Older history comes from the CSV in Phase 5.
/// </summary>
public sealed class TwitchImportService(IAppDbContext db, ITwitchApi twitch, TimeProvider clock)
{
    /// <summary>A broadcast whose end is this recent may still be going; it is imported on a later run.</summary>
    private static readonly TimeSpan StillLive = TimeSpan.FromMinutes(15);

    public async Task<ImportResultDto> ImportAsync(Guid userId, CancellationToken cancellationToken)
    {
        IReadOnlyList<TwitchPastBroadcast> found;
        try
        {
            found = await twitch.GetPastBroadcastsAsync(cancellationToken);
        }
        catch (TwitchNotConnectedException)
        {
            throw new ConflictException("Twitch is not connected. Reconnect it in Settings to import past broadcasts.");
        }
        catch (TwitchApiException)
        {
            throw new ConflictException("Twitch did not answer. Try again in a moment.");
        }

        var now = clock.GetUtcNow();
        var finished = found.Where(b => b.StartedAt + b.Length <= now - StillLive).ToList();
        var keys = finished.Select(Key).ToList();
        var known = (await db.Streams.Where(s => s.TwitchStreamId != null && keys.Contains(s.TwitchStreamId)).Select(s => s.TwitchStreamId!).ToListAsync(cancellationToken)).ToHashSet();

        var fresh = finished.Where(b => !known.Contains(Key(b))).ToList();
        var from = fresh.Count == 0 ? now : fresh.Min(b => b.StartedAt).AddMinutes(-120);
        var to = fresh.Count == 0 ? now : fresh.Max(b => b.StartedAt).AddMinutes(60);
        var planned = await db.Streams.Where(s => s.Status == BroadcastStatuses.Scheduled && s.DeletedAt == null && s.StartsAt >= from && s.StartsAt <= to).ToListAsync(cancellationToken);

        int added = 0, completed = 0;
        foreach (var b in fresh.OrderBy(b => b.StartedAt))
        {
            if (planned.FirstOrDefault(p => p.MatchesBroadcast(b.StartedAt)) is { } match)
            {
                match.MarkBroadcast(Key(b), b.StartedAt, b.Length);
                planned.Remove(match);
                completed++;
            }
            else
            {
                db.Streams.Add(Broadcast.FromTwitchBroadcast(Key(b), b.Title, b.StartedAt, b.Length, userId));
                added++;
            }
        }

        if (added + completed > 0)
        {
            db.AuditLog.Add(AuditLogEntry.Record(userId, "streams.imported", now, "integration", "twitch"));
        }

        await db.SaveChangesAsync(cancellationToken);
        return new ImportResultDto(added, completed, finished.Count - fresh.Count);
    }

    /// <summary>Twitch's stream id links a broadcast to EventSub later; a VOD without one falls back to its video id.</summary>
    private static string Key(TwitchPastBroadcast b) => b.StreamId ?? $"video:{b.VideoId}";
}
