using Shouldly;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Domain.Tests.Streams;

public sealed class StreamStatsTests
{
    private static readonly Guid Stream = Guid.CreateVersion7();
    private static readonly DateTimeOffset Start = new(2026, 11, 28, 19, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = Start.AddHours(4);

    private static ViewerSample Sample(int minute, int viewers, int chat = 0) => ViewerSample.Record(Stream, Start.AddMinutes(minute), viewers, chat, null);

    [Fact]
    public void Stats_come_from_the_minute_samples()
    {
        var stats = StreamStats.Compute(Stream, [Sample(0, 100, 10), Sample(1, 200, 30), Sample(2, 300, 20)], followersGained: 12, Now);

        stats.AvgViewers.ShouldBe(200m);
        stats.PeakViewers.ShouldBe(300);
        stats.ChatMessages.ShouldBe(60);
        stats.MinutesLive.ShouldBe(3);
        stats.FollowersGained.ShouldBe(12);
        stats.ComputedAt.ShouldBe(Now);
    }

    [Fact]
    public void A_stream_without_samples_gets_zero_stats()
    {
        var stats = StreamStats.Compute(Stream, [], followersGained: 0, Now);

        stats.AvgViewers.ShouldBe(0m);
        stats.PeakViewers.ShouldBe(0);
        stats.MinutesLive.ShouldBe(0);
    }

    [Fact]
    public void Samples_are_truncated_to_the_minute()
    {
        ViewerSample.Record(Stream, Start.AddSeconds(42), 5, 0, null).SampledAt.ShouldBe(Start);
    }

    [Fact]
    public void Recomputing_replaces_the_numbers()
    {
        var stats = StreamStats.Compute(Stream, [Sample(0, 100)], 1, Now);

        stats.Recompute([Sample(0, 100), Sample(1, 300)], 5, Now.AddMinutes(1));

        stats.AvgViewers.ShouldBe(200m);
        stats.FollowersGained.ShouldBe(5);
    }

    [Fact]
    public void Imported_stats_are_taken_as_given()
    {
        var stats = StreamStats.FromImport(Stream, avgViewers: 212.4m, peakViewers: 388, followersGained: 41, chatMessages: 4210, minutesLive: 195, Now);

        stats.AvgViewers.ShouldBe(212.4m);
        stats.MinutesLive.ShouldBe(195);
    }
}
