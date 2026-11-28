using Shouldly;
using TroubleCouple.Domain.Workspaces;

namespace TroubleCouple.Domain.Tests.Workspaces;

public sealed class WorkspaceTests
{
    [Fact]
    public void Create_sets_name_time_zone_and_channel()
    {
        var workspace = Workspace.Create("TroubleCouple", "Europe/Amsterdam", "troublecouple");

        workspace.Name.ShouldBe("TroubleCouple");
        workspace.TimeZone.ShouldBe("Europe/Amsterdam");
        workspace.TwitchChannelLogin.ShouldBe("troublecouple");
    }

    [Fact]
    public void New_entities_get_unique_version_7_ids()
    {
        var a = Workspace.Create("A", "Europe/Amsterdam", "troublecouple");
        var b = Workspace.Create("B", "Europe/Amsterdam", "troublecouple");

        a.Id.ShouldNotBe(b.Id);
        a.Id.Version.ShouldBe(7);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_rejects_an_empty_name(string name) =>
        Should.Throw<ArgumentException>(() => Workspace.Create(name, "Europe/Amsterdam", "troublecouple")).ParamName.ShouldBe("name");

    [Fact]
    public void Create_rejects_a_name_longer_than_80_characters() =>
        Should.Throw<ArgumentException>(() => Workspace.Create(new string('a', 81), "Europe/Amsterdam", "troublecouple")).ParamName.ShouldBe("name");

    [Theory]
    [InlineData("Mars/Olympus_Mons")]
    [InlineData("")]
    public void Create_rejects_an_unknown_time_zone(string timeZone) =>
        Should.Throw<ArgumentException>(() => Workspace.Create("TroubleCouple", timeZone, "troublecouple")).ParamName.ShouldBe("timeZone");

    [Theory]
    [InlineData("abc")]
    [InlineData("has space")]
    [InlineData("this_login_is_far_too_long_x")]
    public void Create_rejects_an_invalid_twitch_login(string login) =>
        Should.Throw<ArgumentException>(() => Workspace.Create("TroubleCouple", "Europe/Amsterdam", login)).ParamName.ShouldBe("twitchChannelLogin");

    [Fact]
    public void Rename_trims_and_validates()
    {
        var workspace = Workspace.Create("TroubleCouple", "Europe/Amsterdam", "troublecouple");

        workspace.Rename("  Trouble Club  ");

        workspace.Name.ShouldBe("Trouble Club");
        Should.Throw<ArgumentException>(() => workspace.Rename(""));
    }
}
