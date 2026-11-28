using Shouldly;
using TroubleCouple.Domain.Common;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Domain.Tests.Streams;

public sealed class BroadcastTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 14, 0, 0, TimeSpan.Zero);
    private static readonly Guid Category = Guid.CreateVersion7();
    private static readonly Guid By = Guid.CreateVersion7();

    private static BroadcastDetails Details(
        string title = "Lethal Company with chat: quota or bust", DateTimeOffset? startsAt = null, int duration = 180,
        string description = "", string[]? tags = null, Guid? category = null) =>
        new(title, category ?? Category, startsAt ?? Now.AddDays(2), duration, description, tags ?? ["English"], PostDiscordAlert: true);

    private static Broadcast Scheduled() => Broadcast.Create(Details(), BroadcastStatuses.Scheduled, By, Now);

    [Fact]
    public void A_scheduled_stream_waits_for_twitch_and_a_draft_never_does()
    {
        Scheduled().SyncStatus.ShouldBe(SyncStatuses.Pending);
        Broadcast.Create(Details(), BroadcastStatuses.Draft, By, Now).SyncStatus.ShouldBe(SyncStatuses.NotSynced);
    }

    [Theory]
    [InlineData("", "title", "Give the stream a title so viewers know what to expect")]
    [InlineData("   ", "title", "Give the stream a title so viewers know what to expect")]
    public void Titles_are_required(string title, string field, string message)
    {
        var error = Should.Throw<DomainValidationException>(() => Broadcast.Create(Details(title: title), BroadcastStatuses.Scheduled, By, Now));
        error.Field.ShouldBe(field);
        error.Message.ShouldBe(message);
    }

    [Fact]
    public void Each_rule_names_its_field()
    {
        Field(Details(title: new string('x', 141))).ShouldBe(("title", "Use at most 140 characters"));
        Field(Details(startsAt: Now.AddMinutes(-1))).ShouldBe(("startsAt", "Pick a time in the future"));
        Field(Details(duration: 59)).ShouldBe(("durationMin", "Choose a length between 1 and 12 hours"));
        Field(Details(duration: 721)).ShouldBe(("durationMin", "Choose a length between 1 and 12 hours"));
        Field(Details(description: new string('x', 301))).ShouldBe(("description", "Keep the description to 300 characters"));
        Field(Details(tags: [.. Enumerable.Range(1, 11).Select(i => $"tag{i}")])).ShouldBe(("tags", "Use up to 10 tags of 25 characters or less"));
        Field(Details(tags: [new string('t', 26)])).ShouldBe(("tags", "Use up to 10 tags of 25 characters or less"));
        Field(Details(category: Guid.Empty)).ShouldBe(("categoryId", "Choose a category"));
    }

    private static (string, string) Field(BroadcastDetails details)
    {
        var e = Should.Throw<DomainValidationException>(() => Broadcast.Create(details, BroadcastStatuses.Scheduled, By, Now));
        return (e.Field, e.Message);
    }

    [Fact]
    public void Tags_are_trimmed_and_deduplicated()
    {
        Broadcast.Create(Details(tags: [" Co-op ", "co-op", "Horror", ""]), BroadcastStatuses.Draft, By, Now).Tags.ShouldBe(["Co-op", "Horror"]);
    }

    [Fact]
    public void Publishing_a_draft_schedules_it_and_queues_twitch()
    {
        var draft = Broadcast.Create(Details(), BroadcastStatuses.Draft, By, Now);

        draft.Publish(Now);

        draft.Status.ShouldBe(BroadcastStatuses.Scheduled);
        draft.SyncStatus.ShouldBe(SyncStatuses.Pending);
    }

    [Fact]
    public void A_draft_whose_time_has_passed_cannot_be_published()
    {
        var draft = Broadcast.Create(Details(startsAt: Now.AddHours(1)), BroadcastStatuses.Draft, By, Now);

        Should.Throw<DomainValidationException>(() => draft.Publish(Now.AddHours(2))).Field.ShouldBe("startsAt");
    }

    [Fact]
    public void Editing_a_draft_keeps_it_away_from_twitch()
    {
        var draft = Broadcast.Create(Details(), BroadcastStatuses.Draft, By, Now);

        draft.Update(Details(title: "New title"), Now);

        draft.Title.ShouldBe("New title");
        draft.SyncStatus.ShouldBe(SyncStatuses.NotSynced);
        draft.NeedsTwitch.ShouldBeFalse();
    }

    [Fact]
    public void Cancelling_keeps_the_reason_and_only_reaches_twitch_when_a_segment_exists()
    {
        var withSegment = Scheduled();
        withSegment.SetSegment("seg-1");
        withSegment.Cancel("Both down with the flu", Now);
        withSegment.Status.ShouldBe(BroadcastStatuses.Cancelled);
        withSegment.CancelReason.ShouldBe("Both down with the flu");
        withSegment.NeedsTwitch.ShouldBeTrue();

        var never = Broadcast.Create(Details(), BroadcastStatuses.Draft, By, Now);
        never.Cancel(null, Now);
        never.NeedsTwitch.ShouldBeFalse();
    }

    [Fact]
    public void Ended_and_cancelled_streams_cannot_be_edited_or_published()
    {
        var stream = Scheduled();
        stream.Cancel(null, Now);

        Should.Throw<InvalidOperationException>(() => stream.Update(Details(), Now));
        Should.Throw<InvalidOperationException>(() => stream.Publish(Now));
        Should.Throw<InvalidOperationException>(() => stream.Cancel(null, Now));
    }

    [Fact]
    public void Delete_can_be_undone_for_24_hours()
    {
        var stream = Scheduled();

        stream.Delete(Now);
        stream.DeletedAt.ShouldBe(Now);
        stream.Restore(Now.AddHours(23));
        stream.DeletedAt.ShouldBeNull();

        stream.Delete(Now);
        Should.Throw<InvalidOperationException>(() => stream.Restore(Now.AddHours(25)));
    }

    [Fact]
    public void Sync_results_are_recorded()
    {
        var stream = Scheduled();

        stream.SetSegment("seg-1");
        stream.MarkSynced();
        stream.TwitchSegmentId.ShouldBe("seg-1");
        stream.SyncStatus.ShouldBe(SyncStatuses.Synced);

        stream.MarkSyncFailed("Invalid category_id");
        stream.SyncStatus.ShouldBe(SyncStatuses.Failed);
        stream.SyncError.ShouldBe("Invalid category_id");
    }
}

public sealed class WorkspaceTimeTests
{
    [Fact]
    public void Local_time_converts_with_daylight_saving()
    {
        WorkspaceTime.ToUtc(new DateOnly(2027, 1, 15), new TimeOnly(20, 0), "Europe/Amsterdam").ShouldBe(new DateTimeOffset(2027, 1, 15, 19, 0, 0, TimeSpan.Zero));
        WorkspaceTime.ToUtc(new DateOnly(2027, 7, 15), new TimeOnly(20, 0), "Europe/Amsterdam").ShouldBe(new DateTimeOffset(2027, 7, 15, 18, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void A_time_skipped_by_the_clock_change_moves_forward()
    {
        // 28 Mar 2027 02:30 does not exist in Amsterdam (clocks go from 02:00 to 03:00).
        WorkspaceTime.ToUtc(new DateOnly(2027, 3, 28), new TimeOnly(2, 30), "Europe/Amsterdam").ShouldBe(new DateTimeOffset(2027, 3, 28, 1, 30, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Utc_converts_back_to_local_for_display()
    {
        var (date, time) = WorkspaceTime.ToLocal(new DateTimeOffset(2027, 7, 15, 18, 0, 0, TimeSpan.Zero), "Europe/Amsterdam");
        date.ShouldBe(new DateOnly(2027, 7, 15));
        time.ShouldBe(new TimeOnly(20, 0));
    }
}

public sealed class BroadcastImportTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 14, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Started = new(2026, 11, 26, 19, 4, 0, TimeSpan.Zero);

    [Fact]
    public void A_past_broadcast_becomes_an_ended_stream_without_a_category()
    {
        var b = Broadcast.FromTwitchBroadcast("40000001", "Nightmare difficulty, no flashlights", Started, TimeSpan.FromMinutes(195), Guid.CreateVersion7());

        b.Status.ShouldBe(BroadcastStatuses.Ended);
        b.CategoryId.ShouldBeNull();
        b.TwitchStreamId.ShouldBe("40000001");
        b.StartsAt.ShouldBe(Started);
        b.ActualStartedAt.ShouldBe(Started);
        b.ActualEndedAt.ShouldBe(Started.AddMinutes(195));
        b.DurationMin.ShouldBe(195);
        b.NeedsTwitch.ShouldBeFalse();
        b.SyncStatus.ShouldBe(SyncStatuses.NotSynced);
    }

    [Fact]
    public void Short_long_and_untitled_broadcasts_are_kept_as_they_happened()
    {
        Broadcast.FromTwitchBroadcast("1", "  ", Started, TimeSpan.FromMinutes(12), Guid.CreateVersion7()).Title.ShouldBe("Untitled broadcast");
        Broadcast.FromTwitchBroadcast("2", "Marathon", Started, TimeSpan.FromHours(14), Guid.CreateVersion7()).DurationMin.ShouldBe(840);
    }

    [Fact]
    public void A_planned_stream_that_was_broadcast_is_completed_instead_of_duplicated()
    {
        var details = new BroadcastDetails("Planned", Guid.CreateVersion7(), Started.AddMinutes(-4), 180, "", [], true);
        var planned = Broadcast.Create(details, BroadcastStatuses.Scheduled, Guid.CreateVersion7(), Now.AddDays(-5));

        planned.MatchesBroadcast(Started).ShouldBeTrue();
        planned.MatchesBroadcast(Started.AddMinutes(-130)).ShouldBeFalse(); // went live more than an hour before the plan
        planned.MarkBroadcast("40000001", Started, TimeSpan.FromMinutes(201));

        planned.Status.ShouldBe(BroadcastStatuses.Ended);
        planned.TwitchStreamId.ShouldBe("40000001");
        planned.ActualEndedAt.ShouldBe(Started.AddMinutes(201));
        planned.Title.ShouldBe("Planned");
    }
}

public sealed class PastBroadcastEditTests
{
    private static readonly DateTimeOffset Started = new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_past_broadcast_can_get_its_game_title_and_notes_without_touching_its_times()
    {
        var b = Broadcast.FromTwitchBroadcast("40000002", "BIRTHDAY STREAM", Started, TimeSpan.FromMinutes(90), Guid.CreateVersion7());
        var game = Guid.CreateVersion7();
        var revision = b.Revision;

        b.CorrectRecord("Birthday stream: games with friends", game, "Cake at 21:00", ["Special", "Dutch"]);

        b.Title.ShouldBe("Birthday stream: games with friends");
        b.CategoryId.ShouldBe(game);
        b.Description.ShouldBe("Cake at 21:00");
        b.Tags.ShouldBe(["Special", "Dutch"]);
        b.StartsAt.ShouldBe(Started);
        b.DurationMin.ShouldBe(90);
        b.Status.ShouldBe(BroadcastStatuses.Ended);
        b.NeedsTwitch.ShouldBeFalse();
        b.Revision.ShouldBe(revision + 1);
    }

    [Fact]
    public void The_same_rules_apply_to_titles_and_tags()
    {
        var b = Broadcast.FromTwitchBroadcast("1", "x", Started, TimeSpan.FromMinutes(90), Guid.CreateVersion7());

        Should.Throw<DomainValidationException>(() => b.CorrectRecord(" ", null, "", [])).Field.ShouldBe("title");
        Should.Throw<DomainValidationException>(() => b.CorrectRecord("ok", null, new string('x', 301), [])).Field.ShouldBe("description");
    }

    [Fact]
    public void Only_ended_streams_are_corrected_this_way()
    {
        var details = new BroadcastDetails("Planned", Guid.CreateVersion7(), Started.AddDays(10), 180, "", [], true);
        var planned = Broadcast.Create(details, BroadcastStatuses.Scheduled, Guid.CreateVersion7(), Started);

        Should.Throw<InvalidOperationException>(() => planned.CorrectRecord("x", null, "", []));
    }
}

public sealed class BroadcastLiveTests
{
    private static readonly DateTimeOffset Planned = new(2026, 11, 30, 19, 0, 0, TimeSpan.Zero);

    private static Broadcast Scheduled() =>
        Broadcast.Create(new BroadcastDetails("Planned", Guid.CreateVersion7(), Planned, 180, "", [], true), BroadcastStatuses.Scheduled, Guid.CreateVersion7(), Planned.AddDays(-2));

    [Fact]
    public void A_planned_stream_goes_live_and_ends()
    {
        var s = Scheduled();

        s.GoLive("40000009", Planned.AddMinutes(3));
        s.Status.ShouldBe(BroadcastStatuses.Live);
        s.ActualStartedAt.ShouldBe(Planned.AddMinutes(3));
        s.TwitchStreamId.ShouldBe("40000009");

        s.End(Planned.AddMinutes(200));
        s.Status.ShouldBe(BroadcastStatuses.Ended);
        s.ActualEndedAt.ShouldBe(Planned.AddMinutes(200));
        s.DurationMin.ShouldBe(197);
    }

    [Fact]
    public void An_unplanned_stream_is_recorded_as_live()
    {
        var s = Broadcast.CreateUnplanned("40000010", "Surprise stream", null, Planned, Guid.CreateVersion7());

        s.Status.ShouldBe(BroadcastStatuses.Live);
        s.StartsAt.ShouldBe(Planned);
        s.NeedsTwitch.ShouldBeFalse();
    }

    [Fact]
    public void The_category_follows_the_channel_while_live()
    {
        var s = Broadcast.CreateUnplanned("40000010", "Surprise stream", null, Planned, Guid.CreateVersion7());
        var game = Guid.CreateVersion7();

        s.UpdateWhileLive("New title", game);

        s.Title.ShouldBe("New title");
        s.CategoryId.ShouldBe(game);
    }

    [Fact]
    public void Ending_a_stream_that_is_not_live_does_nothing()
    {
        var s = Scheduled();
        s.End(Planned);
        s.Status.ShouldBe(BroadcastStatuses.Scheduled);
    }
}
