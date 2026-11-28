using Microsoft.AspNetCore.Mvc;
using TroubleCouple.Application.Team;

namespace TroubleCouple.Api.Controllers;

[ApiController]
[Route("api/team")]
public sealed class TeamController(TeamService team) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<TeamMemberDto>> List(CancellationToken ct) => team.ListAsync(ct);
}
