using Shouldly;
using TroubleCouple.Domain.Analytics;

namespace TroubleCouple.Domain.Tests.Analytics;

public sealed class ChannelDailyStatsTests
{
    [Fact]
    public void Followers_gained_is_the_difference_with_the_day_before()
    {
        var yesterday = ChannelDailyStats.Snapshot(new DateOnly(2026, 11, 27), 1200, 40, previous: null, minutesStreamed: 0);
        var today = ChannelDailyStats.Snapshot(new DateOnly(2026, 11, 28), 1212, 41, yesterday, minutesStreamed: 195);

        yesterday.FollowersGained.ShouldBe(0);
        today.FollowersGained.ShouldBe(12);
        today.MinutesStreamed.ShouldBe(195);
    }

    [Fact]
    public void Losing_followers_is_recorded_as_a_negative_day()
    {
        var yesterday = ChannelDailyStats.Snapshot(new DateOnly(2026, 11, 27), 1200, 40, null, 0);

        ChannelDailyStats.Snapshot(new DateOnly(2026, 11, 28), 1195, 40, yesterday, 0).FollowersGained.ShouldBe(-5);
    }
}
