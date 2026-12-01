using Shouldly;
using TroubleCouple.Domain.Common;
using TroubleCouple.Domain.Sessions;

namespace TroubleCouple.Domain.Tests.Sessions;

public sealed class GamingSessionTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 13, 50, 0, TimeSpan.Zero);
    private static readonly Guid Host = Guid.NewGuid();

    private static GamingSession Session(int max = 4, DateTimeOffset? startsAt = null, string title = "Viewer crew #13", string? notes = null) =>
        GamingSession.Create(Guid.NewGuid(), title, startsAt ?? Now.AddDays(2), SessionPlatforms.Pc, max, Host, null, SessionAudiences.Everyone, notes, Now);

    private static Guid M() => Guid.NewGuid();

    [Fact]
    public void Joining_fills_slots_then_the_waitlist_in_order()
    {
        var s = Session(max: 2);

        s.Join(M(), null, ParticipantSources.Discord, Now).ShouldBe(new JoinResult(ParticipantStatuses.Joined, null, true));
        s.Join(null, Guid.NewGuid(), ParticipantSources.Hub, Now).ShouldBe(new JoinResult(ParticipantStatuses.Joined, null, true));
        s.Join(M(), null, ParticipantSources.Discord, Now).ShouldBe(new JoinResult(ParticipantStatuses.Waitlisted, 1, true));
        s.Join(M(), null, ParticipantSources.Discord, Now).ShouldBe(new JoinResult(ParticipantStatuses.Waitlisted, 2, true));

        (s.JoinedCount, s.WaitingCount).ShouldBe((2, 2));
    }

    [Fact]
    public void Joining_twice_changes_nothing()
    {
        var s = Session(max: 2);
        var a = M();
        var b = M();
        s.Join(a, null, ParticipantSources.Discord, Now);
        s.Join(M(), null, ParticipantSources.Discord, Now);
        s.Join(b, null, ParticipantSources.Discord, Now);

        s.Join(a, null, ParticipantSources.Discord, Now).ShouldBe(new JoinResult(ParticipantStatuses.Joined, null, false));
        s.Join(b, null, ParticipantSources.Discord, Now).ShouldBe(new JoinResult(ParticipantStatuses.Waitlisted, 1, false));
        s.Participants.Count.ShouldBe(3);
    }

    [Fact]
    public void Leaving_promotes_the_first_waitlisted_and_renumbers()
    {
        var s = Session(max: 2);
        var player = M();
        var (w1, w2, w3) = (M(), M(), M());
        s.Join(player, null, ParticipantSources.Discord, Now);
        s.Join(M(), null, ParticipantSources.Discord, Now);
        s.Join(w1, null, ParticipantSources.Discord, Now);
        s.Join(w2, null, ParticipantSources.Discord, Now);
        s.Join(w3, null, ParticipantSources.Discord, Now);

        var left = s.Leave(player, null, Now);

        left.Changed.ShouldBeTrue();
        left.Promoted!.MemberId.ShouldBe(w1);
        s.Participants.Single(p => p.MemberId == w1).Status.ShouldBe(ParticipantStatuses.Joined);
        s.Participants.Single(p => p.MemberId == w1).WaitlistPosition.ShouldBeNull();
        s.Participants.Single(p => p.MemberId == w2).WaitlistPosition.ShouldBe(1);
        s.Participants.Single(p => p.MemberId == w3).WaitlistPosition.ShouldBe(2);
        s.Leave(player, null, Now).ShouldBe(new LeaveResult(false, null));
    }

    [Fact]
    public void Leaving_from_the_waitlist_renumbers_without_promoting()
    {
        var s = Session(max: 2);
        var (player, w1, w2) = (M(), M(), M());
        s.Join(player, null, ParticipantSources.Discord, Now);
        s.Join(M(), null, ParticipantSources.Discord, Now);
        s.Join(w1, null, ParticipantSources.Discord, Now);
        s.Join(w2, null, ParticipantSources.Discord, Now);

        var left = s.Leave(w1, null, Now);

        (left.Changed, left.Promoted).ShouldBe((true, (SessionParticipant?)null));
        s.Participants.Single(p => p.MemberId == w2).WaitlistPosition.ShouldBe(1);
        s.JoinedCount.ShouldBe(2);
    }

    [Fact]
    public void Cancelled_and_started_sessions_refuse_join_and_leave()
    {
        var cancelled = Session();
        var member = M();
        cancelled.Join(member, null, ParticipantSources.Discord, Now);
        cancelled.Cancel(Now);
        Should.Throw<DomainConflictException>(() => cancelled.Join(M(), null, ParticipantSources.Discord, Now)).Message.ShouldBe("This session was cancelled.");
        Should.Throw<DomainConflictException>(() => cancelled.Leave(member, null, Now)).Message.ShouldBe("This session was cancelled.");

        var started = Session(startsAt: Now.AddMinutes(10));
        started.Join(member, null, ParticipantSources.Discord, Now);
        var later = Now.AddMinutes(11);
        Should.Throw<DomainConflictException>(() => started.Join(M(), null, ParticipantSources.Discord, later)).Message.ShouldBe("This session already started.");
        Should.Throw<DomainConflictException>(() => started.Leave(member, null, later)).Message.ShouldBe("This session already started.");
    }

    [Fact]
    public void Shown_status_is_full_soon_or_open()
    {
        var s = Session(max: 2, startsAt: Now.AddHours(12).AddMinutes(1));
        s.ShownStatus(Now).ShouldBe(SessionShownStatuses.Open);
        s.ShownStatus(Now.AddMinutes(2)).ShouldBe(SessionShownStatuses.Soon);
        s.Join(M(), null, ParticipantSources.Discord, Now);
        s.Join(M(), null, ParticipantSources.Discord, Now);
        s.ShownStatus(Now).ShouldBe(SessionShownStatuses.Full);
    }

    [Fact]
    public void Validation_uses_the_prototype_sentences()
    {
        Should.Throw<DomainValidationException>(() => Session(title: " ")).ShouldSatisfyAllConditions(
            e => e.Field.ShouldBe("title"), e => e.Message.ShouldBe("Add a title for the session"));
        Should.Throw<DomainValidationException>(() => Session(title: new string('x', 81))).Field.ShouldBe("title");
        Should.Throw<DomainValidationException>(() => Session(startsAt: Now)).ShouldSatisfyAllConditions(
            e => e.Field.ShouldBe("startsAt"), e => e.Message.ShouldBe("Pick a future date"));
        Should.Throw<DomainValidationException>(() => Session(max: 1)).Field.ShouldBe("maxPlayers");
        Should.Throw<DomainValidationException>(() => Session(max: 33)).Field.ShouldBe("maxPlayers");
        Should.Throw<DomainValidationException>(() => Session(notes: new string('x', 501))).Field.ShouldBe("notes");
        Should.Throw<DomainValidationException>(() =>
            GamingSession.Create(Guid.NewGuid(), "x", Now.AddDays(1), "amiga", 4, Host, null, SessionAudiences.Everyone, null, Now)).Field.ShouldBe("platform");
        Should.Throw<DomainValidationException>(() =>
            GamingSession.Create(Guid.NewGuid(), "x", Now.AddDays(1), SessionPlatforms.Pc, 4, Host, null, "friends", null, Now)).Field.ShouldBe("audience");
    }

    [Fact]
    public void Max_players_cannot_drop_below_joined()
    {
        var s = Session(max: 4);
        for (var i = 0; i < 3; i++)
        {
            s.Join(M(), null, ParticipantSources.Discord, Now);
        }

        var e = Should.Throw<DomainValidationException>(() =>
            s.Edit(s.CategoryId, s.Title, s.StartsAt, s.Platform, 2, s.VoiceChannelId, s.Audience, s.Notes, Now));
        (e.Field, e.Message).ShouldBe(("maxPlayers", "3 players already joined. Keep at least 3 slots."));
        s.Edit(s.CategoryId, "Renamed", s.StartsAt, s.Platform, 3, s.VoiceChannelId, s.Audience, s.Notes, Now);
        (s.Title, s.MaxPlayers).ShouldBe(("Renamed", 3));
    }

    [Fact]
    public void Raising_max_players_promotes_from_the_waitlist()
    {
        var s = Session(max: 2);
        s.Join(M(), null, ParticipantSources.Discord, Now);
        s.Join(M(), null, ParticipantSources.Discord, Now);
        var waiting = M();
        s.Join(waiting, null, ParticipantSources.Discord, Now);

        var promoted = s.Edit(s.CategoryId, s.Title, s.StartsAt, s.Platform, 3, s.VoiceChannelId, s.Audience, s.Notes, Now);

        promoted.Single().MemberId.ShouldBe(waiting);
        (s.JoinedCount, s.WaitingCount).ShouldBe((3, 0));
    }

    [Fact]
    public void A_result_needs_a_past_session_and_a_joined_mvp()
    {
        var s = Session(startsAt: Now.AddHours(1));
        var mvp = M();
        s.Join(mvp, null, ParticipantSources.Discord, Now);
        var mvpId = s.Participants.Single().Id;

        Should.Throw<DomainConflictException>(() => s.SetResult("Won", mvpId, Now)).Message.ShouldBe("Add the result once the session has started.");
        var later = Now.AddHours(3);
        Should.Throw<DomainValidationException>(() => s.SetResult("Won", Guid.NewGuid(), later)).Field.ShouldBe("mvp");
        Should.Throw<DomainValidationException>(() => s.SetResult(new string('x', 201), null, later)).Field.ShouldBe("result");

        s.SetResult("  3 of 4 missions cleared ", mvpId, later);
        (s.ResultText, s.MvpParticipantId, s.Status).ShouldBe(("3 of 4 missions cleared", (Guid?)mvpId, SessionStatuses.Completed));
        s.IsPast(later).ShouldBeTrue();
    }

    [Fact]
    public void A_session_that_started_cannot_be_cancelled()
    {
        var s = Session(startsAt: Now.AddHours(1));

        Should.Throw<DomainConflictException>(() => s.Cancel(Now.AddHours(2))).Message.ShouldBe("This session already started.");
        s.Status.ShouldBe(SessionStatuses.Scheduled);
    }

    [Fact]
    public void Postponing_after_the_reminder_sends_a_new_one()
    {
        var s = Session(startsAt: Now.AddMinutes(40));
        s.MarkReminded(Now.AddMinutes(10));

        s.Edit(s.CategoryId, s.Title, Now.AddDays(1), s.Platform, s.MaxPlayers, s.VoiceChannelId, s.Audience, s.Notes, Now.AddMinutes(20));

        s.ReminderSentAt.ShouldBeNull();
    }

    [Fact]
    public void Editing_without_moving_the_start_keeps_the_reminder()
    {
        var s = Session(startsAt: Now.AddMinutes(40));
        s.MarkReminded(Now.AddMinutes(10));

        s.Edit(s.CategoryId, "Renamed", s.StartsAt, s.Platform, s.MaxPlayers, s.VoiceChannelId, s.Audience, s.Notes, Now.AddMinutes(20));

        s.ReminderSentAt.ShouldBe(Now.AddMinutes(10));
    }
}
