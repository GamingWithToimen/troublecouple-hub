using Shouldly;
using TroubleCouple.Domain.Community;

namespace TroubleCouple.Domain.Tests.Community;

public sealed class ModerationQueueItemTests
{
    private static readonly DateTimeOffset Held = new(2026, 11, 28, 13, 50, 0, TimeSpan.Zero);

    private static ModerationQueueItem Item() => ModerationQueueItem.Hold("msg-1", null, "trollface", "bad words", "Harassment, level 2", Held);

    [Fact]
    public void A_hold_expires_after_five_minutes()
    {
        var item = Item();
        item.Status.ShouldBe(QueueStatuses.Pending);
        item.IsExpired(Held.AddMinutes(4).AddSeconds(59)).ShouldBeFalse();
        item.IsExpired(Held.AddMinutes(5).AddSeconds(1)).ShouldBeTrue();

        item.Resolve(QueueStatuses.Allowed, null, Held.AddMinutes(1));
        item.IsExpired(Held.AddHours(1)).ShouldBeFalse();
    }

    [Fact]
    public void Resolving_twice_keeps_the_first_result()
    {
        var item = Item();
        var user = Guid.NewGuid();
        item.Resolve(QueueStatuses.Allowed, user, Held.AddMinutes(1));

        Should.Throw<InvalidOperationException>(() => item.Resolve(QueueStatuses.Denied, user, Held.AddMinutes(2)));
        item.Status.ShouldBe(QueueStatuses.Allowed);
        item.ResolvedByUserId.ShouldBe(user);
        item.ResolvedAt.ShouldBe(Held.AddMinutes(1));
    }

    [Fact]
    public void Resolving_to_pending_is_refused()
    {
        Should.Throw<ArgumentException>(() => Item().Resolve(QueueStatuses.Pending, null, Held));
    }

    [Fact]
    public void Purging_clears_the_text()
    {
        var item = Item();
        item.PurgeText();
        item.MessageText.ShouldBe(string.Empty);
    }
}
