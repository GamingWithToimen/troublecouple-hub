using Shouldly;
using TroubleCouple.Domain.Common;
using TroubleCouple.Domain.Community;

namespace TroubleCouple.Domain.Tests.Community;

public sealed class CommunityEventTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 13, 50, 0, TimeSpan.Zero);

    [Fact]
    public void Events_need_a_name_and_a_future_time()
    {
        var e = CommunityEvent.Create("  Movie night  ", CommunityEventTypes.DiscordEvent, Now.AddDays(1), Guid.NewGuid(), Now);
        e.Name.ShouldBe("Movie night");

        var noName = Should.Throw<DomainValidationException>(() => CommunityEvent.Create(" ", CommunityEventTypes.StreamEvent, Now.AddDays(1), null, Now));
        noName.Message.ShouldBe("Name the event");
        noName.Field.ShouldBe("name");
        Should.Throw<DomainValidationException>(() => CommunityEvent.Create(new string('x', 81), CommunityEventTypes.StreamEvent, Now.AddDays(1), null, Now))
            .Field.ShouldBe("name");

        var past = Should.Throw<DomainValidationException>(() => CommunityEvent.Create("Late", CommunityEventTypes.StreamEvent, Now, null, Now));
        past.Message.ShouldBe("Pick a time in the future");
        past.Field.ShouldBe("time");

        Should.Throw<DomainValidationException>(() => CommunityEvent.Create("Odd", "party", Now.AddDays(1), null, Now)).Field.ShouldBe("type");
    }

    [Fact]
    public void The_discord_event_id_is_stored()
    {
        var e = CommunityEvent.Create("Movie night", CommunityEventTypes.DiscordEvent, Now.AddDays(1), null, Now);
        e.SetDiscordEventId("9988");
        e.DiscordScheduledEventId.ShouldBe("9988");
    }
}
