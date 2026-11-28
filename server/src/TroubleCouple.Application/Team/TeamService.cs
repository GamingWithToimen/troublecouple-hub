using TroubleCouple.Application.Auth;

namespace TroubleCouple.Application.Team;

public sealed record TeamMemberDto(Guid Id, string DisplayName, string? AvatarUrl, string TeamRole, string Access);

/// <summary>GET /api/team. Under D2c/D25 this is the shared account; invitations come when moderators are needed.</summary>
public sealed class TeamService(IHubUsers users)
{
    public async Task<IReadOnlyList<TeamMemberDto>> ListAsync(CancellationToken cancellationToken) =>
        [.. (await users.ListAsync(cancellationToken)).Select(u => new TeamMemberDto(u.Id, u.DisplayName, u.AvatarUrl, u.TeamRole, u.TeamRole == "moderator" ? "Granted areas" : "Full access"))];
}
