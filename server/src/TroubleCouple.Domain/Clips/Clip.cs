using TroubleCouple.Domain.Common;

namespace TroubleCouple.Domain.Clips;

public static class ClipKinds
{
    /// <summary>A Helix clip, made by anyone in the community.</summary>
    public const string Clip = "clip";

    /// <summary>A Helix video of type highlight, exported by the channel.</summary>
    public const string Highlight = "highlight";

    /// <summary>An mp4 the team uploaded to the hub (decision D31); never on Twitch.</summary>
    public const string Upload = "upload";

    public static readonly IReadOnlyList<string> All = [Clip, Highlight, Upload];
}

/// <summary>The hub's review workflow (decision D6). Only sync sets Processing; the team picks one of <see cref="Settable"/>.</summary>
public static class ClipStatuses
{
    public const string Published = "published";
    public const string Processing = "processing";
    public const string Draft = "draft";
    public const string Archived = "archived";

    public static readonly IReadOnlyList<string> All = [Published, Processing, Draft, Archived];

    public static readonly IReadOnlyList<string> Settable = [Published, Draft, Archived];
}

/// <summary>A clip or highlight from Twitch with the hub's review status (database.md §3.4; no likes, decision D5).</summary>
public sealed class Clip : Entity, IAuditable
{
    private static readonly TimeSpan FirstDay = TimeSpan.FromHours(24);

    private Clip()
    {
    }

    public string Kind { get; private set; } = ClipKinds.Clip;

    public string TwitchId { get; private set; } = string.Empty;

    public string Title { get; private set; } = string.Empty;

    public Guid? CategoryId { get; private set; }

    /// <summary>Denormalised for search and display; Twitch may know a game the hub has no category row for yet.</summary>
    public string? GameName { get; private set; }

    public string CreatorName { get; private set; } = string.Empty;

    public Guid? StreamId { get; private set; }

    /// <summary>The VOD a clip was cut from (Helix <c>video_id</c>); for a highlight, its own video id.</summary>
    public string? VideoId { get; private set; }

    public DateTimeOffset CreatedAtTwitch { get; private set; }

    public int DurationSec { get; private set; }

    public int ViewCount { get; private set; }

    /// <summary>Decision D5: views in the first 24 hours, the "Fastest start" sort. Frozen once the clip is a day old.</summary>
    public int ViewsFirst24h { get; private set; }

    public string ThumbnailUrl { get; private set; } = string.Empty;

    public string Url { get; private set; } = string.Empty;

    public string HubStatus { get; private set; } = ClipStatuses.Processing;

    public DateTimeOffset LastSyncedAt { get; private set; }

    /// <summary>When the "clip gets 1,000 views" Discord alert went out (once).</summary>
    public DateTimeOffset? ViewsMilestoneNotifiedAt { get; private set; }

    /// <summary>When the clip feed posted it automatically (once); Share to Discord posts regardless.</summary>
    public DateTimeOffset? DiscordPostedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static Clip FromTwitch(
        string kind, string twitchId, string title, Guid? categoryId, string? gameName, string creatorName, DateTimeOffset createdAtTwitch,
        int durationSec, int viewCount, string thumbnailUrl, string url, string? videoId, Guid? streamId, DateTimeOffset now)
    {
        var clip = new Clip
        {
            Kind = kind,
            TwitchId = twitchId,
            CreatorName = creatorName,
            CreatedAtTwitch = createdAtTwitch,
            DurationSec = Math.Max(0, durationSec),
            Url = url,
            VideoId = videoId,
            StreamId = streamId,
            HubStatus = ClipStatuses.Processing,
        };
        clip.ApplySync(title, viewCount, thumbnailUrl, categoryId, gameName, now);
        return clip;
    }

    /// <summary>
    /// An mp4 the team uploaded (D31). It starts as Draft (the team chose to add it), the hub serves the file itself, and
    /// <see cref="TwitchId"/> carries an "upload:" key so the unique index still holds.
    /// </summary>
    public static Clip FromUpload(string title, string uploaderName, int durationSec, DateTimeOffset now)
    {
        var clip = new Clip
        {
            Kind = ClipKinds.Upload,
            Title = title,
            CreatorName = uploaderName,
            CreatedAtTwitch = now,
            DurationSec = Math.Max(0, durationSec),
            HubStatus = ClipStatuses.Draft,
            LastSyncedAt = now,
        };
        clip.TwitchId = $"upload:{clip.Id}";
        clip.Url = $"/api/clips/{clip.Id}/media";
        return clip;
    }

    /// <summary>What Twitch says now. The review status is the team's and never changes here.</summary>
    public void ApplySync(string title, int viewCount, string thumbnailUrl, Guid? categoryId, string? gameName, DateTimeOffset now)
    {
        Title = title;
        ViewCount = Math.Max(0, viewCount);
        ThumbnailUrl = thumbnailUrl;
        CategoryId = categoryId;
        GameName = gameName;
        LastSyncedAt = now;
        if (now - CreatedAtTwitch < FirstDay)
        {
            ViewsFirst24h = ViewCount;
        }
    }

    public void SetStatus(string status)
    {
        if (!ClipStatuses.Settable.Contains(status))
        {
            throw new DomainValidationException("status", "Choose Published, Draft or Archived");
        }

        HubStatus = status;
    }

    public void MarkMilestoneNotified(DateTimeOffset now) => ViewsMilestoneNotifiedAt ??= now;

    public void MarkPostedToDiscord(DateTimeOffset now) => DiscordPostedAt ??= now;

    public void LinkStream(Guid? streamId) => StreamId = streamId;
}
