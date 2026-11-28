using Shouldly;
using TroubleCouple.Domain.Outbox;

namespace TroubleCouple.Domain.Tests.Outbox;

public sealed class OutboxMessageTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 14, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Transient_failure_backs_off_1_5_15_60_then_fails()
    {
        var m = OutboxMessage.Create("twitch.schedule.upsert", "stream", Guid.CreateVersion7(), "{}", Now);

        var waits = new List<TimeSpan>();
        var t = Now;
        for (var i = 0; i < 4; i++)
        {
            m.RetryLater("Twitch is down", t).ShouldBeFalse();
            waits.Add(m.NextAttemptAt - t);
            t = m.NextAttemptAt;
        }

        waits.ShouldBe([TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromHours(1)]);
        m.RetryLater("Twitch is down", t).ShouldBeTrue();
        m.Status.ShouldBe(OutboxStatuses.Failed);
        m.Attempts.ShouldBe(5);
    }

    [Fact]
    public void Delayed_messages_wait_for_the_undo_window()
    {
        OutboxMessage.Create("twitch.schedule.delete", "stream", null, "{}", Now, TimeSpan.FromSeconds(7)).NextAttemptAt.ShouldBe(Now.AddSeconds(7));
    }

    [Fact]
    public void Retry_now_starts_over()
    {
        var m = OutboxMessage.Create("twitch.schedule.upsert", null, null, "{}", Now);
        m.FailPermanently("Invalid category_id", Now);

        m.RetryNow(Now.AddMinutes(3));

        m.Status.ShouldBe(OutboxStatuses.Pending);
        m.Attempts.ShouldBe(0);
        m.NextAttemptAt.ShouldBe(Now.AddMinutes(3));
    }
}
