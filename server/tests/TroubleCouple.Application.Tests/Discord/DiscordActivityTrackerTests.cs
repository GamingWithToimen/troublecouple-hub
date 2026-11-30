using Shouldly;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Discord;

namespace TroubleCouple.Application.Tests.Discord;

public sealed class DiscordActivityTrackerTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 28, 20, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Day = new(2026, 11, 28);

    private static MessageSeen Message(int i, string channel = "general", string? text = null) =>
        new(channel, $"m{i}", "u1", "NachtUil", false, [], text ?? $"message {i}", At.AddSeconds(i));

    [Fact]
    public void Recent_messages_keep_the_last_five_newest_first()
    {
        var tracker = new DiscordActivityTracker();
        for (var i = 1; i <= 7; i++)
        {
            tracker.Record(Message(i), Day);
        }

        tracker.Recent.Select(m => m.Text).ShouldBe(["message 7", "message 6", "message 5", "message 4", "message 3"]);
    }

    [Fact]
    public void A_message_without_text_reads_as_an_image()
    {
        var tracker = new DiscordActivityTracker();
        tracker.Record(Message(1, text: ""), Day);

        tracker.Recent.Single().Text.ShouldBe("posted an image");
    }

    [Fact]
    public void Counts_are_kept_per_channel_and_day_until_taken()
    {
        var tracker = new DiscordActivityTracker();
        tracker.Record(Message(1, "general"), Day);
        tracker.Record(Message(2, "general"), Day);
        tracker.Record(Message(3, "clips"), Day.AddDays(1));
        tracker.Record(new MemberJoined("u9", "zoe_plays", At), Day);

        var counters = tracker.TakeCounters();

        counters.MessagesPerChannel[Day]["general"].ShouldBe(2);
        counters.MessagesPerChannel[Day.AddDays(1)]["clips"].ShouldBe(1);
        counters.Joins[Day].ShouldBe(1);
        tracker.TakeCounters().IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void More_than_30_joins_in_a_minute_is_a_raid_and_locks_once_per_10_minutes()
    {
        var tracker = new DiscordActivityTracker();
        for (var i = 0; i < 31; i++)
        {
            tracker.Record(new MemberJoined($"u{i}", "x", At.AddSeconds(i)), Day);
        }

        tracker.IsRaid(At.AddSeconds(31)).ShouldBeTrue();
        tracker.IsRaid(At.AddSeconds(95)).ShouldBeFalse(); // the early joins left the window
        tracker.TryStartRaidLock(At).ShouldBeTrue();
        tracker.TryStartRaidLock(At.AddMinutes(5)).ShouldBeFalse();
        tracker.TryStartRaidLock(At.AddMinutes(11)).ShouldBeTrue();
    }

    [Fact]
    public void Messages_seen_during_a_recount_are_counted_once()
    {
        var tracker = new DiscordActivityTracker();
        tracker.TakeMessages(Day, Day, At);

        // Delivered late but sent before the recount's cutoff: the history already has it.
        tracker.Record(new MessageSeen("general", "late", "u1", "NachtUil", false, [], "hi", At.AddSeconds(-1)), Day);
        tracker.Record(new MessageSeen("general", "new", "u1", "NachtUil", false, [], "hi", At.AddSeconds(1)), Day);

        tracker.TakeCounters().MessagesPerChannel[Day]["general"].ShouldBe(1);
    }
}
