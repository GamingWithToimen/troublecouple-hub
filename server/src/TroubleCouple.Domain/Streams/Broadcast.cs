using TroubleCouple.Domain.Common;

namespace TroubleCouple.Domain.Streams;

public static class BroadcastStatuses
{
    public const string Draft = "draft";
    public const string Scheduled = "scheduled";
    public const string Live = "live";
    public const string Ended = "ended";
    public const string Cancelled = "cancelled";

    public static readonly IReadOnlyList<string> All = [Draft, Scheduled, Live, Ended, Cancelled];
}

/// <summary>Whether the latest change reached the Twitch schedule (shown on the stream, database.md §3.3).</summary>
public static class SyncStatuses
{
    public const string NotSynced = "not_synced";
    public const string Pending = "pending";
    public const string Synced = "synced";
    public const string Failed = "failed";

    public static readonly IReadOnlyList<string> All = [NotSynced, Pending, Synced, Failed];
}

/// <summary>What the stream form edits. Description and tags stay in the hub (decision D8).</summary>
public sealed record BroadcastDetails(
    string Title, Guid CategoryId, DateTimeOffset StartsAt, int DurationMin, string? Description, IReadOnlyList<string> Tags, bool PostDiscordAlert);

/// <summary>A planned, live or past stream (table <c>streams</c>; "Stream" would clash with System.IO.Stream).</summary>
public sealed class Broadcast : Entity, IAuditable
{
    public const int MaxTitle = 140;
    public const int MaxDescription = 300;
    public const int MaxTags = 10;
    public const int MaxTagLength = 25;
    public const int MinDuration = 60;
    public const int MaxDuration = 720;
    public static readonly TimeSpan UndoDeleteWindow = TimeSpan.FromHours(24);

    private Broadcast()
    {
    }

    public string Title { get; private set; } = string.Empty;

    /// <summary>Null only for broadcasts imported from Twitch: past broadcasts (VODs) do not say which game was played.</summary>
    public Guid? CategoryId { get; private set; }

    public DateTimeOffset StartsAt { get; private set; }

    public int DurationMin { get; private set; }

    public string Status { get; private set; } = BroadcastStatuses.Draft;

    public string Description { get; private set; } = string.Empty;

    public List<string> Tags { get; private set; } = [];

    public bool PostDiscordAlert { get; private set; }

    public string? CancelReason { get; private set; }

    public string? TwitchSegmentId { get; private set; }

    public string? TwitchStreamId { get; private set; }

    public DateTimeOffset? ActualStartedAt { get; private set; }

    public DateTimeOffset? ActualEndedAt { get; private set; }

    public string SyncStatus { get; private set; } = SyncStatuses.NotSynced;

    public string? SyncError { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    /// <summary>PostgreSQL xmin: guards against two writes racing in the database.</summary>
    public uint Version { get; private set; }

    /// <summary>
    /// The ETag for If-Match (api.md §1): counts changes people make, not the sync results the outbox records,
    /// so a form opened before Twitch confirmed the stream can still be saved.
    /// </summary>
    public int Revision { get; private set; } = 1;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Twitch has (or should have) a segment for this stream. Drafts never reach Twitch.</summary>
    public bool NeedsTwitch => Status == BroadcastStatuses.Scheduled || (Status == BroadcastStatuses.Cancelled && TwitchSegmentId is not null);

    public static Broadcast Create(BroadcastDetails details, string status, Guid byUserId, DateTimeOffset now)
    {
        if (status is not (BroadcastStatuses.Draft or BroadcastStatuses.Scheduled))
        {
            throw new DomainValidationException("status", "Choose Scheduled or Draft");
        }

        var broadcast = new Broadcast { Status = status, CreatedByUserId = byUserId };
        broadcast.Apply(details, now);
        broadcast.QueueSyncIfNeeded();
        return broadcast;
    }

    public void Update(BroadcastDetails details, DateTimeOffset now)
    {
        EnsurePlanned();
        Apply(details, now);
        Revision++;
        QueueSyncIfNeeded();
    }

    public void Publish(DateTimeOffset now)
    {
        if (Status != BroadcastStatuses.Draft)
        {
            throw new InvalidOperationException("Only drafts can be published.");
        }

        EnsureFuture(StartsAt, now);
        Status = BroadcastStatuses.Scheduled;
        Revision++;
        QueueSyncIfNeeded();
    }

    public void Cancel(string? reason, DateTimeOffset now)
    {
        EnsurePlanned();
        Status = BroadcastStatuses.Cancelled;
        CancelReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        Revision++;
        QueueSyncIfNeeded();
    }

    public void Delete(DateTimeOffset now)
    {
        if (Status == BroadcastStatuses.Live)
        {
            throw new InvalidOperationException("A live stream cannot be deleted.");
        }

        DeletedAt = now;
        Revision++;
    }

    /// <summary>
    /// Joins a restarted stream (decision D28): this stream now runs from its own start to the end of
    /// <paramref name="later"/>, which is deleted but keeps its Twitch id so "Import from Twitch" does not bring it back.
    /// </summary>
    public void AbsorbContinuation(Broadcast later, DateTimeOffset now)
    {
        if (Status != BroadcastStatuses.Ended || later.Status != BroadcastStatuses.Ended)
        {
            throw new InvalidOperationException("Only streams that have ended can be joined.");
        }

        var start = ActualStartedAt ?? StartsAt;
        var end = later.ActualEndedAt ?? later.StartsAt.AddMinutes(later.DurationMin);
        ActualStartedAt = start;
        ActualEndedAt = end;
        DurationMin = Math.Clamp((int)Math.Round((end - start).TotalMinutes), 1, 2880);
        Revision++;
        later.Delete(now);
    }

    public void Restore(DateTimeOffset now)
    {
        if (DeletedAt is null || now - DeletedAt > UndoDeleteWindow)
        {
            throw new InvalidOperationException("This stream can no longer be restored.");
        }

        DeletedAt = null;
        Revision++;
    }

    /// <summary>
    /// A past broadcast found on Twitch with no planned stream (decision D27). Twitch keeps past broadcasts for
    /// 7 days on Affiliate channels, so older history comes from the Creator Dashboard CSV (Phase 5).
    /// </summary>
    public static Broadcast FromTwitchBroadcast(string twitchStreamId, string title, DateTimeOffset startedAt, TimeSpan length, Guid byUserId)
    {
        var trimmed = title.Trim();
        var broadcast = new Broadcast
        {
            Title = trimmed.Length == 0 ? "Untitled broadcast" : trimmed[..Math.Min(trimmed.Length, MaxTitle)],
            Status = BroadcastStatuses.Ended,
            StartsAt = startedAt,
            CreatedByUserId = byUserId,
        };
        broadcast.MarkBroadcast(twitchStreamId, startedAt, length);
        return broadcast;
    }

    /// <summary>Marks streams that came from the Creator Dashboard CSV (D28); the day follows the prefix.</summary>
    public const string CsvKeyPrefix = "csv:";

    public static string CsvKey(DateOnly day) => $"{CsvKeyPrefix}{day:yyyy-MM-dd}";

    /// <summary>
    /// A day of the Creator Dashboard CSV with no stream in the hub (D28). Twitch exports totals per day, so the start
    /// time is not known: <see cref="ActualStartedAt"/> stays empty and the start-time heatmap leaves the stream out.
    /// </summary>
    public static Broadcast FromCsvDay(DateOnly day, DateTimeOffset startsAt, int minutesStreamed, Guid byUserId) =>
        new()
        {
            Title = "Twitch stream",
            Status = BroadcastStatuses.Ended,
            StartsAt = startsAt,
            DurationMin = Math.Clamp(minutesStreamed, 1, 2880),
            Description = "Imported from the Twitch Creator Dashboard CSV. Twitch exports totals per day, so the start time is not known.",
            TwitchStreamId = CsvKey(day),
            CreatedByUserId = byUserId,
        };

    /// <summary>EventSub stream.online with no plan to match (D10): recorded as an unplanned stream.</summary>
    public static Broadcast CreateUnplanned(string twitchStreamId, string title, Guid? categoryId, DateTimeOffset startedAt, Guid byUserId)
    {
        var trimmed = title.Trim();
        return new Broadcast
        {
            Title = trimmed.Length == 0 ? "Untitled broadcast" : trimmed[..Math.Min(trimmed.Length, MaxTitle)],
            CategoryId = categoryId,
            Status = BroadcastStatuses.Live,
            StartsAt = startedAt,
            DurationMin = 1,
            TwitchStreamId = twitchStreamId,
            ActualStartedAt = startedAt,
            CreatedByUserId = byUserId,
            // An unplanned stream still gets the go-live alert (the plan's switch only exists for planned ones).
            PostDiscordAlert = true,
        };
    }

    /// <summary>The planned stream went live on Twitch.</summary>
    public void GoLive(string twitchStreamId, DateTimeOffset startedAt)
    {
        TwitchStreamId = twitchStreamId;
        ActualStartedAt = startedAt;
        Status = BroadcastStatuses.Live;
        SyncStatus = SyncStatuses.NotSynced;
        SyncError = null;
    }

    /// <summary>channel.update during a stream: the title or game changed on Twitch.</summary>
    public void UpdateWhileLive(string? title, Guid? categoryId)
    {
        if (!string.IsNullOrWhiteSpace(title))
        {
            var t = title.Trim();
            Title = t[..Math.Min(t.Length, MaxTitle)];
        }

        CategoryId = categoryId ?? CategoryId;
    }

    /// <summary>stream.offline: the stream is over; its length is what actually happened.</summary>
    public void End(DateTimeOffset endedAt)
    {
        if (Status != BroadcastStatuses.Live)
        {
            return;
        }

        ActualEndedAt = endedAt;
        DurationMin = Math.Max(1, (int)Math.Round((endedAt - (ActualStartedAt ?? StartsAt)).TotalMinutes));
        Status = BroadcastStatuses.Ended;
    }

    /// <summary>Decision D10: a broadcast belongs to the scheduled stream planned 60 min before to 120 min after it went live.</summary>
    public bool MatchesBroadcast(DateTimeOffset startedAt) =>
        Status == BroadcastStatuses.Scheduled && DeletedAt is null && startedAt >= StartsAt.AddMinutes(-60) && startedAt <= StartsAt.AddMinutes(120);

    /// <summary>Records what actually happened on Twitch; the stream is over.</summary>
    public void MarkBroadcast(string twitchStreamId, DateTimeOffset startedAt, TimeSpan length)
    {
        TwitchStreamId = twitchStreamId;
        ActualStartedAt = startedAt;
        ActualEndedAt = startedAt + length;
        DurationMin = Math.Max(1, (int)Math.Round(length.TotalMinutes));
        Status = BroadcastStatuses.Ended;
        SyncStatus = SyncStatuses.NotSynced;
        SyncError = null;
    }

    /// <summary>
    /// Fixes the record of a stream that already happened on Twitch: game, title, notes. Its times came from Twitch
    /// and stay as they are, and nothing is sent to the Twitch schedule.
    /// </summary>
    public void CorrectRecord(string? title, Guid? categoryId, string? description, IReadOnlyList<string> tags)
    {
        if (Status != BroadcastStatuses.Ended)
        {
            throw new InvalidOperationException("Only streams that have ended can be corrected this way.");
        }

        var (t, d, tagList) = ValidateText(title, description, tags);
        Title = t;
        CategoryId = categoryId;
        Description = d;
        Tags = tagList;
        Revision++;
    }

    public void SetSegment(string? segmentId) => TwitchSegmentId = segmentId;

    public void MarkSyncPending()
    {
        SyncStatus = SyncStatuses.Pending;
        SyncError = null;
    }

    public void MarkSynced()
    {
        SyncStatus = SyncStatuses.Synced;
        SyncError = null;
    }

    public void MarkSyncFailed(string error)
    {
        SyncStatus = SyncStatuses.Failed;
        SyncError = error;
    }

    private void QueueSyncIfNeeded()
    {
        if (NeedsTwitch)
        {
            MarkSyncPending();
        }
        else
        {
            SyncStatus = SyncStatuses.NotSynced;
            SyncError = null;
        }
    }

    private void EnsurePlanned()
    {
        if (Status is not (BroadcastStatuses.Draft or BroadcastStatuses.Scheduled))
        {
            throw new InvalidOperationException($"A {Status} stream cannot be changed.");
        }
    }

    private static void EnsureFuture(DateTimeOffset startsAt, DateTimeOffset now)
    {
        if (startsAt <= now)
        {
            throw new DomainValidationException("startsAt", "Pick a time in the future");
        }
    }

    private static (string Title, string Description, List<string> Tags) ValidateText(string? rawTitle, string? rawDescription, IReadOnlyList<string> rawTags)
    {
        var title = rawTitle?.Trim() ?? string.Empty;
        if (title.Length == 0)
        {
            throw new DomainValidationException("title", "Give the stream a title so viewers know what to expect");
        }

        if (title.Length > MaxTitle)
        {
            throw new DomainValidationException("title", "Use at most 140 characters");
        }

        var description = rawDescription?.Trim() ?? string.Empty;
        if (description.Length > MaxDescription)
        {
            throw new DomainValidationException("description", "Keep the description to 300 characters");
        }

        var tags = rawTags.Select(t => t.Trim()).Where(t => t.Length > 0).DistinctBy(t => t.ToLowerInvariant()).ToList();
        if (tags.Count > MaxTags || tags.Any(t => t.Length > MaxTagLength))
        {
            throw new DomainValidationException("tags", "Use up to 10 tags of 25 characters or less");
        }

        return (title, description, tags);
    }

    private void Apply(BroadcastDetails d, DateTimeOffset now)
    {
        var (title, description, tags) = ValidateText(d.Title, d.Description, d.Tags);

        if (d.CategoryId == Guid.Empty)
        {
            throw new DomainValidationException("categoryId", "Choose a category");
        }

        EnsureFuture(d.StartsAt, now);
        if (d.DurationMin is < MinDuration or > MaxDuration)
        {
            throw new DomainValidationException("durationMin", "Choose a length between 1 and 12 hours");
        }

        Title = title;
        CategoryId = d.CategoryId;
        StartsAt = d.StartsAt;
        DurationMin = d.DurationMin;
        Description = description;
        Tags = tags;
        PostDiscordAlert = d.PostDiscordAlert;
    }
}
