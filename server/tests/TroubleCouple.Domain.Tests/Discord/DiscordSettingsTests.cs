using Shouldly;
using TroubleCouple.Domain.Common;
using TroubleCouple.Domain.Discord;

namespace TroubleCouple.Domain.Tests.Discord;

public sealed class DiscordSettingsTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Birthday_shout_outs_cannot_be_turned_on()
    {
        var modules = DiscordBotModules.Default();

        Should.Throw<DomainValidationException>(() => modules.Set(birthdayShoutouts: true)).Message.ShouldBe("Birthday shout-outs are coming later");
        modules.Set(clipFeed: false);
        modules.ClipFeed.ShouldBeFalse();
        modules.GoLiveAlerts.ShouldBeTrue();
    }

    [Fact]
    public void An_announcement_starts_pending_and_records_the_message_id()
    {
        var userId = Guid.CreateVersion7();
        var a = DiscordAnnouncement.Create("555", "none", "  Tonight at 20:00!  ", userId, Now);

        a.Status.ShouldBe(DiscordAnnouncementStatuses.Pending);
        a.Message.ShouldBe("Tonight at 20:00!");

        a.MarkPosted("999", Now.AddSeconds(2));
        a.Status.ShouldBe(DiscordAnnouncementStatuses.Posted);
        a.DiscordMessageId.ShouldBe("999");
        a.PostedAt.ShouldBe(Now.AddSeconds(2));
    }

    [Fact]
    public void An_empty_announcement_is_refused()
    {
        Should.Throw<DomainValidationException>(() => DiscordAnnouncement.Create("555", "none", " ", Guid.CreateVersion7(), Now)).Field.ShouldBe("message");
    }

    [Fact]
    public void Saving_notifications_validates_both_templates()
    {
        var settings = DiscordNotificationSettings.Default();

        Should.Throw<DomainValidationException>(() => settings.Update(settings.ToUpdate() with { Template = "Hi {viewers}" })).Field.ShouldBe("template");
        Should.Throw<DomainValidationException>(() => settings.Update(settings.ToUpdate() with { WelcomeTemplate = "Hi {title}" })).Message
            .ShouldBe("Unknown variable {title}. Use {member}.");
        settings.Template.ShouldBe(DiscordTemplate.DefaultGoLive);
    }

    [Fact]
    public void A_removed_channel_or_role_is_cleared_from_the_settings()
    {
        var settings = DiscordNotificationSettings.Default();
        settings.Update(settings.ToUpdate() with { GoLiveChannelId = "1", Mention = "role:7" });

        settings.Forget(existingChannelIds: ["2"], existingRoleIds: ["8"]);

        settings.GoLiveChannelId.ShouldBeNull();
        settings.Mention.ShouldBe("none");
    }
}
