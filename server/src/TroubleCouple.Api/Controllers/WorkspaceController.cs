using Microsoft.AspNetCore.Mvc;
using TroubleCouple.Application.Workspaces;

namespace TroubleCouple.Api.Controllers;

/// <summary>Thin controller: binds the request and calls one application service method (architecture.md §5).</summary>
[ApiController]
[Route("api/workspace")]
public sealed class WorkspaceController(WorkspaceService workspaces) : ControllerBase
{
    // Public until sign-in lands: the response holds no personal or secret data.
    [HttpGet]
    public Task<WorkspaceDto> Get(CancellationToken cancellationToken) => workspaces.GetAsync(cancellationToken);
}
