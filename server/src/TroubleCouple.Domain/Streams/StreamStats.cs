namespace TroubleCouple.Domain.Streams;

/// <summary>One minute of a live stream (database.md §3.3). This is the only viewer history there is: Twitch keeps none.</summary>
public sealed class ViewerSample
{
    private ViewerSample()
    {
    }

    public Guid StreamId { get; private set; }

    public DateTimeOffset SampledAt { get; private set; }

    public int ViewerCount { get; private set; }

    /// <summary>Messages counted in that minute; their content is never stored.</summary>
    public int ChatMessages { get; private set; }

    public Guid? CategoryId { get; private set; }

    public static ViewerSample Record(Guid streamId, DateTimeOffset at, int viewers, int chatMessages, Guid? categoryId) =>
        new()
        {
            StreamId = streamId,
            SampledAt = new DateTimeOffset(at.Year, at.Month, at.Day, at.Hour, at.Minute, 0, at.Offset).ToUniversalTime(),
            ViewerCount = Math.Max(0, viewers),
            ChatMessages = Math.Max(0, chatMessages),
            CategoryId = categoryId,
        };
}

/// <summary>Per-stream numbers, computed when the stream ends and recomputable; feeds every per-stream chart.</summary>
public sealed class StreamStats
{
    private StreamStats()
    {
    }

    public Guid StreamId { get; private set; }

    public decimal AvgViewers { get; private set; }

    public int PeakViewers { get; private set; }

    public int FollowersGained { get; private set; }

    public int ChatMessages { get; private set; }

    public int MinutesLive { get; private set; }

    public DateTimeOffset ComputedAt { get; private set; }

    public static StreamStats Compute(Guid streamId, IReadOnlyList<ViewerSample> samples, int followersGained, DateTimeOffset now)
    {
        var stats = new StreamStats { StreamId = streamId };
        stats.Recompute(samples, followersGained, now);
        return stats;
    }

    /// <summary>From the Creator Dashboard CSV (decision D27): Twitch's own numbers for streams before the hub.</summary>
    public static StreamStats FromImport(Guid streamId, decimal avgViewers, int peakViewers, int followersGained, int chatMessages, int minutesLive, DateTimeOffset now) =>
        new()
        {
            StreamId = streamId,
            AvgViewers = Math.Max(0, avgViewers),
            PeakViewers = Math.Max(0, peakViewers),
            FollowersGained = followersGained,
            ChatMessages = Math.Max(0, chatMessages),
            MinutesLive = Math.Max(0, minutesLive),
            ComputedAt = now,
        };

    public void Recompute(IReadOnlyList<ViewerSample> samples, int followersGained, DateTimeOffset now)
    {
        AvgViewers = samples.Count == 0 ? 0 : Math.Round((decimal)samples.Average(s => s.ViewerCount), 1);
        PeakViewers = samples.Count == 0 ? 0 : samples.Max(s => s.ViewerCount);
        ChatMessages = samples.Sum(s => s.ChatMessages);
        MinutesLive = samples.Count;
        FollowersGained = followersGained;
        ComputedAt = now;
    }

    public void ReplaceWithImport(decimal avgViewers, int peakViewers, int followersGained, int chatMessages, int minutesLive, DateTimeOffset now)
    {
        AvgViewers = Math.Max(0, avgViewers);
        PeakViewers = Math.Max(0, peakViewers);
        FollowersGained = followersGained;
        ChatMessages = Math.Max(0, chatMessages);
        MinutesLive = Math.Max(0, minutesLive);
        ComputedAt = now;
    }
}
