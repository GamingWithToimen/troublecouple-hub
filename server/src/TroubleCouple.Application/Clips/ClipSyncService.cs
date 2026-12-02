using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Clips;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Clips;

public sealed record ClipSyncResult(int Added, int Updated);

/// <summary>
/// Brings clips and highlights from Twitch into the hub (integrations.md §1). New items start as Processing (D6);
/// a re-sync refreshes what Twitch knows and never touches the team's review status.
/// </summary>
public sealed class ClipSyncService(IAppDbContext db, ITwitchApi twitch, TimeProvider clock, ILiveNotifier notifier, Discord.DiscordNotificationService discord)
{
    private static readonly TimeSpan RecentWindow = TimeSpan.FromHours(48);
    private static readonly TimeSpan YoungClip = TimeSpan.FromDays(30);

    private readonly Dictionary<string, (Guid? Id, string? Name)> _games = [];

    /// <summary>Clips made in the last 48 hours (every 5 minutes).</summary>
    public async Task<ClipSyncResult> SyncRecentAsync(CancellationToken cancellationToken)
    {
        var found = await twitch.GetClipsAsync(clock.GetUtcNow() - RecentWindow, cancellationToken);
        return await UpsertClipsAsync(found, push: true, cancellationToken);
    }

    /// <summary>
    /// "Import all from Twitch": every clip of the channel Twitch returns (most viewed first, up to about 1,000). Clips
    /// older than the 48-hour window are already public, so they come in as Published; newer ones are reviewed as usual.
    /// Known clips keep their status. Nothing is pushed: the person who pressed the button sees the result.
    /// </summary>
    public async Task<ClipSyncResult> ImportChannelAsync(CancellationToken cancellationToken)
    {
        var found = await twitch.GetClipsAsync(null, cancellationToken);
        return await UpsertClipsAsync(found, push: false, cancellationToken, publishBefore: clock.GetUtcNow() - RecentWindow);
    }

    /// <summary>The channel's highlights (every 30 minutes).</summary>
    public async Task<ClipSyncResult> SyncHighlightsAsync(CancellationToken cancellationToken)
    {
        // Twitch pagination can repeat an item; one row per id (the unique index would refuse the second).
        var found = (await twitch.GetHighlightsAsync(cancellationToken)).GroupBy(h => h.Id).Select(g => g.Last()).ToList();
        var now = clock.GetUtcNow();
        var ids = found.Select(h => h.Id).ToList();
        var known = await db.Clips.Where(c => ids.Contains(c.TwitchId)).ToDictionaryAsync(c => c.TwitchId, cancellationToken);
        var exporter = await db.Workspaces.Select(w => w.Name).FirstAsync(cancellationToken);

        var added = new List<Clip>();
        foreach (var h in found)
        {
            if (known.TryGetValue(h.Id, out var clip))
            {
                clip.ApplySync(h.Title, h.ViewCount, h.ThumbnailUrl, clip.CategoryId, clip.GameName, now);
                continue;
            }

            clip = Clip.FromTwitch(ClipKinds.Highlight, h.Id, h.Title, null, null, exporter, h.CreatedAt, h.DurationSec, h.ViewCount, h.ThumbnailUrl, h.Url, h.Id, null, now);
            db.Clips.Add(clip);
            added.Add(clip);
        }

        await RaiseAsync(added, now, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await PushAsync(added, cancellationToken);
        return new ClipSyncResult(added.Count, found.Count - added.Count);
    }

    /// <summary>"Sync from Twitch": recent clips and highlights at once.</summary>
    public async Task<ClipSyncResult> SyncAllAsync(CancellationToken cancellationToken)
    {
        var clips = await SyncRecentAsync(cancellationToken);
        var highlights = await SyncHighlightsAsync(cancellationToken);
        return new ClipSyncResult(clips.Added + highlights.Added, clips.Updated + highlights.Updated);
    }

    /// <summary>
    /// View counts of known clips: hourly for clips under 30 days old, daily for all. A clip Twitch no longer returns
    /// keeps its row and last numbers.
    /// </summary>
    public async Task RefreshViewsAsync(bool includeOlderThan30Days, CancellationToken cancellationToken)
    {
        var since = clock.GetUtcNow() - YoungClip;
        var ids = await db.Clips
            .Where(c => c.Kind == ClipKinds.Clip && (includeOlderThan30Days || c.CreatedAtTwitch >= since))
            .OrderBy(c => c.TwitchId)
            .Select(c => c.TwitchId)
            .ToListAsync(cancellationToken);
        if (ids.Count == 0)
        {
            return;
        }

        await UpsertClipsAsync(await twitch.GetClipsByIdAsync(ids, cancellationToken), push: false, cancellationToken);
    }

    private async Task<ClipSyncResult> UpsertClipsAsync(IReadOnlyList<TwitchClip> fromTwitch, bool push, CancellationToken cancellationToken, DateTimeOffset? publishBefore = null)
    {
        // Twitch pagination can repeat a clip; one row per id (the unique index would refuse the second).
        var found = fromTwitch.GroupBy(c => c.Id).Select(g => g.Last()).ToList();
        if (found.Count == 0)
        {
            return new ClipSyncResult(0, 0);
        }

        var now = clock.GetUtcNow();
        var ids = found.Select(c => c.Id).ToList();
        var known = await db.Clips.Where(c => ids.Contains(c.TwitchId)).ToDictionaryAsync(c => c.TwitchId, cancellationToken);
        var streams = await StreamsAroundAsync(found.Min(c => c.CreatedAt), found.Max(c => c.CreatedAt), cancellationToken);

        var added = new List<Clip>();
        foreach (var c in found)
        {
            var (categoryId, gameName) = await GameAsync(c.GameId, cancellationToken);
            if (known.TryGetValue(c.Id, out var clip))
            {
                clip.ApplySync(c.Title, c.ViewCount, c.ThumbnailUrl, categoryId, gameName, now);
                await discord.QueueMilestoneAsync(clip, cancellationToken);
                continue;
            }

            var streamId = streams.FirstOrDefault(s => s.From <= c.CreatedAt && c.CreatedAt <= s.To).Id;
            clip = Clip.FromTwitch(ClipKinds.Clip, c.Id, c.Title, categoryId, gameName, c.CreatorName, c.CreatedAt, (int)c.Duration, c.ViewCount,
                c.ThumbnailUrl, c.Url, c.VideoId, streamId == Guid.Empty ? null : streamId, now);
            if (c.CreatedAt < publishBefore)
            {
                clip.SetStatus(ClipStatuses.Published);
            }

            db.Clips.Add(clip);
            added.Add(clip);
        }

        if (push)
        {
            await RaiseAsync(added, now, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        if (push)
        {
            await PushAsync(added, cancellationToken);
        }

        return new ClipSyncResult(added.Count, found.Count - added.Count);
    }

    /// <summary>Streams that were on air in the period, with the window a clip must fall in to belong to one.</summary>
    private async Task<List<(Guid Id, DateTimeOffset From, DateTimeOffset To)>> StreamsAroundAsync(DateTimeOffset first, DateTimeOffset last, CancellationToken cancellationToken)
    {
        var from = first.AddDays(-2);
        var rows = await db.Streams.AsNoTracking()
            .Where(s => s.DeletedAt == null && (s.Status == BroadcastStatuses.Ended || s.Status == BroadcastStatuses.Live) && s.StartsAt >= from && s.StartsAt <= last)
            .Select(s => new { s.Id, s.StartsAt, s.DurationMin, s.ActualStartedAt, s.ActualEndedAt, s.Status })
            .ToListAsync(cancellationToken);
        return [.. rows.Select(s =>
        {
            var start = s.ActualStartedAt ?? s.StartsAt;
            var end = s.ActualEndedAt ?? (s.Status == BroadcastStatuses.Live ? DateTimeOffset.MaxValue : start.AddMinutes(s.DurationMin));
            return (s.Id, start, end);
        })];
    }

    /// <summary>The hub category for a Twitch game id, looked up once per sync and added when new.</summary>
    private async Task<(Guid? Id, string? Name)> GameAsync(string? gameId, CancellationToken cancellationToken)
    {
        if (gameId is null)
        {
            return (null, null);
        }

        if (_games.TryGetValue(gameId, out var cached))
        {
            return cached;
        }

        var known = await db.Categories.FirstOrDefaultAsync(c => c.TwitchCategoryId == gameId, cancellationToken);
        if (known is null)
        {
            TwitchCategory? found = null;
            try
            {
                found = await twitch.GetCategoryAsync(gameId, cancellationToken);
            }
            catch (TwitchApiException)
            {
                // The clip still arrives, without a game, and gets one on a later sync.
            }

            if (found is not null)
            {
                known = Category.Create(found.Id, found.Name, found.BoxArtUrl, clock.GetUtcNow());
                db.Categories.Add(known);
            }
        }

        return _games[gameId] = (known?.Id, known?.Name);
    }

    private Task RaiseAsync(List<Clip> added, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (added.Count == 0)
        {
            return Task.CompletedTask;
        }

        IReadOnlyList<Notifications.NotificationSpan> title = added.Count > 1
            ? [new($"{added.Count} new {(added[0].Kind == ClipKinds.Clip ? "clips" : "highlights")}", true), new(" to review", false)]
            : added[0].Kind == ClipKinds.Clip
                ? [new(added[0].CreatorName, true), new($" created a clip: \"{added[0].Title}\"", false)]
                : [new("New highlight", true), new($": \"{added[0].Title}\"", false)];
        return Notifications.NotificationService.RaiseAsync(db, now, new("new_clip", "scissors", title, "/clips", $"clip:{added[0].TwitchId}"), cancellationToken);
    }

    private Task PushAsync(List<Clip> added, CancellationToken cancellationToken) =>
        added.Count == 0
            ? Task.CompletedTask
            : notifier.ClipsChangedAsync(added.Count, added[0].Title, added[0].Kind == ClipKinds.Clip ? added[0].CreatorName : null, cancellationToken);
}
