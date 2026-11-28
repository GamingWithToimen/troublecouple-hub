using Shouldly;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Domain.Tests.Streams;

/// <summary>A stream that was restarted on Twitch leaves two broadcasts; the CSV import joins them (D28).</summary>
public sealed class BroadcastMergeTests
{
    private static readonly Guid User = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 22, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_restarted_stream_becomes_one_stream_from_the_first_start_to_the_last_end()
    {
        var first = Broadcast.FromTwitchBroadcast("316285967443", "BIRTHDAY STREAM", new DateTimeOffset(2026, 11, 24, 11, 55, 0, TimeSpan.Zero), TimeSpan.FromMinutes(186), User);
        var second = Broadcast.FromTwitchBroadcast("316286407123", "BIRTHDAY STREAM", new DateTimeOffset(2026, 11, 24, 15, 2, 0, TimeSpan.Zero), TimeSpan.FromMinutes(348), User);

        first.AbsorbContinuation(second, Now);

        first.StartsAt.ShouldBe(new DateTimeOffset(2026, 11, 24, 11, 55, 0, TimeSpan.Zero));
        first.ActualEndedAt.ShouldBe(new DateTimeOffset(2026, 11, 24, 20, 50, 0, TimeSpan.Zero));
        first.DurationMin.ShouldBe(535);
        first.DeletedAt.ShouldBeNull();
        second.DeletedAt.ShouldBe(Now);
        second.TwitchStreamId.ShouldBe("316286407123"); // kept, so "Import from Twitch" still knows this broadcast
    }

    [Fact]
    public void Only_ended_streams_can_be_joined()
    {
        var plannedAt = new DateTimeOffset(2026, 11, 24, 19, 0, 0, TimeSpan.Zero);
        var planned = Broadcast.Create(new BroadcastDetails("Planned", Guid.CreateVersion7(), plannedAt, 60, "", [], false), BroadcastStatuses.Scheduled, User, plannedAt.AddDays(-1));
        var ended = Broadcast.FromTwitchBroadcast("1", "Planned", plannedAt.AddHours(2), TimeSpan.FromMinutes(30), User);

        Should.Throw<InvalidOperationException>(() => planned.AbsorbContinuation(ended, Now));
    }
}
