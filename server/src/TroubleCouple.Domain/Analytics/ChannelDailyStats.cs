namespace TroubleCouple.Domain.Analytics;

/// <summary>The channel at the end of a day (Amsterdam), written at 00:05 (database.md §3.3). Feeds growth charts.</summary>
public sealed class ChannelDailyStats
{
    private ChannelDailyStats()
    {
    }

    public DateOnly Date { get; private set; }

    public int FollowersTotal { get; private set; }

    public int SubscribersTotal { get; private set; }

    /// <summary>Net change since the day before; negative when people unfollowed.</summary>
    public int FollowersGained { get; private set; }

    public int MinutesStreamed { get; private set; }

    public static ChannelDailyStats Snapshot(DateOnly date, int followersTotal, int subscribersTotal, ChannelDailyStats? previous, int minutesStreamed) =>
        new()
        {
            Date = date,
            FollowersTotal = followersTotal,
            SubscribersTotal = subscribersTotal,
            FollowersGained = previous is null ? 0 : followersTotal - previous.FollowersTotal,
            MinutesStreamed = minutesStreamed,
        };
}
