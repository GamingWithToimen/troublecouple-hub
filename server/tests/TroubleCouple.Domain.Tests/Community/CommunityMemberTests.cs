using Shouldly;
using TroubleCouple.Domain.Common;
using TroubleCouple.Domain.Community;

namespace TroubleCouple.Domain.Tests.Community;

public sealed class CommunityMemberTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 13, 50, 0, TimeSpan.Zero);

    private static CommunityMember Twitch() => CommunityMember.FromTwitch("1001", "pixelpanda_", "PixelPanda_", Now);

    [Fact]
    public void Banned_overrides_every_other_role()
    {
        var m = Twitch();
        m.SetModerator(true);
        m.SetVip(true);
        m.SetBanned(true, Now);

        m.DisplayRole.ShouldBe(MemberRoles.Banned);
        m.BannedAt.ShouldBe(Now);
    }

    [Fact]
    public void A_twitch_member_who_does_not_follow_is_a_viewer_not_a_follower()
    {
        var m = Twitch();
        m.DisplayRole.ShouldBe(MemberRoles.Viewer);
        m.SetFollowed(Now);
        m.DisplayRole.ShouldBe(MemberRoles.Follower);
        m.SetFollowed(null);
        m.DisplayRole.ShouldBe(MemberRoles.Viewer);
    }

    [Fact]
    public void Role_order_is_mod_vip_sub_follower()
    {
        var m = Twitch();
        m.SetFollowed(Now);
        m.DisplayRole.ShouldBe(MemberRoles.Follower);
        m.SetSubscription(true, "1000", 3);
        m.DisplayRole.ShouldBe(MemberRoles.Sub);
        m.SetVip(true);
        m.DisplayRole.ShouldBe(MemberRoles.Vip);
        m.SetModerator(true);
        m.DisplayRole.ShouldBe(MemberRoles.Mod);
        m.SetBanned(false, null);
        m.DisplayRole.ShouldBe(MemberRoles.Mod);
    }

    [Fact]
    public void A_discord_only_member_shows_discord()
    {
        var m = CommunityMember.FromDiscord("555", "nightowl", Now.AddDays(-3), Now);

        m.DisplayRole.ShouldBe(MemberRoles.Discord);
        m.Name.ShouldBe("nightowl");
        m.JoinedDiscordAt.ShouldBe(Now.AddDays(-3));
    }

    [Fact]
    public void First_chat_is_remembered_once()
    {
        var m = Twitch();
        m.RecordChat(3, Now);
        m.RecordChat(2, Now.AddHours(1));

        m.FirstChatAt.ShouldBe(Now);
        m.LastChatAt.ShouldBe(Now.AddHours(1));
        m.ChatMessageCount.ShouldBe(5);
        m.LastSeenAt.ShouldBe(Now.AddHours(1));
    }

    [Fact]
    public void Linking_copies_discord_and_unlinking_gives_it_back()
    {
        var m = Twitch();
        var d = CommunityMember.FromDiscord("555", "nightowl", Now.AddDays(-3), Now);

        m.LinkDiscord(d, LinkSources.Manual);

        m.DiscordUserId.ShouldBe("555");
        m.DiscordUsername.ShouldBe("nightowl");
        m.LinkSource.ShouldBe(LinkSources.Manual);
        m.IsLinked.ShouldBeTrue();

        var back = m.UnlinkDiscord(Now);

        m.DiscordUserId.ShouldBeNull();
        m.LinkSource.ShouldBeNull();
        back.DiscordUserId.ShouldBe("555");
        back.DiscordUsername.ShouldBe("nightowl");
        back.JoinedDiscordAt.ShouldBe(Now.AddDays(-3));
        back.TwitchUserId.ShouldBeNull();
    }

    [Fact]
    public void Linking_a_member_that_has_twitch_is_refused()
    {
        var m = Twitch();
        Should.Throw<InvalidOperationException>(() => m.LinkDiscord(Twitch(), LinkSources.Manual));
    }

    [Fact]
    public void Being_in_the_chatter_list_is_not_chatting()
    {
        var m = Twitch();
        m.Seen(Now.AddHours(2));
        m.LastChatAt.ShouldBeNull();
    }

    [Fact]
    public void Watch_minutes_add_up()
    {
        var m = Twitch();
        m.AddWatchMinutes(5);
        m.AddWatchMinutes(5);
        m.WatchMinutesEstimate.ShouldBe(10);
    }
}

public sealed class MemberNoteTests
{
    [Fact]
    public void Notes_are_one_to_500_characters()
    {
        var now = DateTimeOffset.UnixEpoch;
        MemberNote.Create(Guid.NewGuid(), Guid.NewGuid(), "  ok  ", now).Body.ShouldBe("ok");
        Should.Throw<DomainValidationException>(() => MemberNote.Create(Guid.NewGuid(), Guid.NewGuid(), "   ", now)).Message.ShouldBe("Write a note first");
        Should.Throw<DomainValidationException>(() => MemberNote.Create(Guid.NewGuid(), Guid.NewGuid(), new string('a', 501), now))
            .Message.ShouldBe("Keep notes under 500 characters");
        MemberNote.Create(Guid.NewGuid(), Guid.NewGuid(), new string('a', 500), now).Body.Length.ShouldBe(500);
    }
}
