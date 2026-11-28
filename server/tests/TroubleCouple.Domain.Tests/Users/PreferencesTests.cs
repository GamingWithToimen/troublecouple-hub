using Shouldly;
using TroubleCouple.Domain.Users;

namespace TroubleCouple.Domain.Tests.Users;

public sealed class UserPreferencesTests
{
    private static readonly Guid User = Guid.CreateVersion7();

    [Fact]
    public void Defaults_match_the_prototype()
    {
        var p = UserPreferences.CreateDefault(User);

        p.UserId.ShouldBe(User);
        p.Theme.ShouldBe("midnight");
        p.Accent.ShouldBe("purple");
        p.Density.ShouldBe("comfortable");
        p.SidebarCollapsed.ShouldBeFalse();
        p.QuietHoursEnabled.ShouldBeTrue();
        p.QuietHoursStart.ShouldBe(new TimeOnly(1, 0));
        p.QuietHoursEnd.ShouldBe(new TimeOnly(9, 0));
    }

    [Fact]
    public void Update_accepts_known_values()
    {
        var p = UserPreferences.CreateDefault(User);

        p.Update("oled", "cyan", "compact", sidebarCollapsed: true);

        (p.Theme, p.Accent, p.Density, p.SidebarCollapsed).ShouldBe(("oled", "cyan", "compact", true));
    }

    [Theory]
    [InlineData("light", "purple", "comfortable", "theme")]
    [InlineData("midnight", "orange", "comfortable", "accent")]
    [InlineData("midnight", "purple", "cosy", "density")]
    public void Update_rejects_unknown_values(string theme, string accent, string density, string param)
    {
        var p = UserPreferences.CreateDefault(User);

        Should.Throw<ArgumentException>(() => p.Update(theme, accent, density, false)).ParamName.ShouldBe(param);
    }
}

public sealed class NotificationPreferenceTests
{
    [Fact]
    public void Defaults_cover_eight_events_on_three_channels_with_email_off()
    {
        var defaults = NotificationPreference.DefaultsFor(Guid.CreateVersion7());

        defaults.Count.ShouldBe(24);
        defaults.Select(d => d.EventType).Distinct().Count().ShouldBe(8);
        defaults.Where(d => d.Channel == NotificationChannels.Email).ShouldAllBe(d => !d.Enabled);
    }

    [Theory]
    [InlineData("stream_starts_soon", true, true)]
    [InlineData("new_follower", true, false)]
    [InlineData("automod_held", true, true)]
    [InlineData("weekly_report", true, true)]
    public void Defaults_follow_the_prototype_with_email_moved_to_the_remaining_channels(string evt, bool inApp, bool discordDm)
    {
        var defaults = NotificationPreference.DefaultsFor(Guid.CreateVersion7()).Where(d => d.EventType == evt).ToList();

        defaults.Single(d => d.Channel == NotificationChannels.InApp).Enabled.ShouldBe(inApp);
        defaults.Single(d => d.Channel == NotificationChannels.DiscordDm).Enabled.ShouldBe(discordDm);
    }
}
