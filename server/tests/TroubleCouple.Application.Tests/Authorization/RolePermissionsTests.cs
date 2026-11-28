using Shouldly;
using TroubleCouple.Application.Authorization;

namespace TroubleCouple.Application.Tests.Authorization;

public sealed class RolePermissionsTests
{
    [Fact]
    public void The_owner_can_do_everything()
    {
        RolePermissions.For("owner", []).ShouldBe(Permissions.All, ignoreOrder: true);
    }

    [Fact]
    public void A_co_owner_can_do_everything_except_delete_the_workspace()
    {
        var granted = RolePermissions.For("co_owner", []);

        granted.ShouldNotContain(Permissions.WorkspaceDelete);
        granted.Count.ShouldBe(Permissions.All.Count - 1);
    }

    [Fact]
    public void A_moderator_only_gets_the_granted_areas()
    {
        var granted = RolePermissions.For("moderator", ["community", "clips"]);

        granted.ShouldBe([Permissions.ClipsRead, Permissions.ClipsWrite, Permissions.CommunityRead, Permissions.CommunityWrite, Permissions.CommunityBan], ignoreOrder: true);
    }

    [Fact]
    public void A_moderator_never_gets_VIP_integrations_team_streams_or_workspace_rights()
    {
        var granted = RolePermissions.For("moderator", ["clips", "community", "discord", "sessions", "analytics"]);

        granted.ShouldNotContain(Permissions.CommunityVip);
        granted.ShouldNotContain(Permissions.IntegrationsManage);
        granted.ShouldNotContain(Permissions.TeamManage);
        granted.ShouldNotContain(Permissions.StreamsWrite);
        granted.ShouldNotContain(Permissions.WorkspaceDelete);
    }

    [Fact]
    public void Unknown_roles_and_areas_grant_nothing()
    {
        RolePermissions.For("admin", []).ShouldBeEmpty();
        RolePermissions.For("moderator", ["everything"]).ShouldBeEmpty();
    }
}
