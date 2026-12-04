using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TroubleCouple.Api.Auth;
using TroubleCouple.Application.Authorization;
using TroubleCouple.Application.Workspaces;

namespace TroubleCouple.Api.Controllers;

/// <summary>Thin controller: binds the request and calls one application service method (architecture.md §5).</summary>
[ApiController]
[Route("api/workspace")]
public sealed class WorkspaceController(WorkspaceService workspaces, WorkspaceDeletionService deletion) : ControllerBase
{
    [HttpGet]
    public Task<WorkspaceDto> Get(CancellationToken cancellationToken) => workspaces.GetAsync(cancellationToken);

    /// <summary>Delete workspace (Phase 11): everything goes and the user is signed out.</summary>
    [HttpDelete]
    [Authorize(Policy = Permissions.WorkspaceDelete)]
    public async Task<IActionResult> Delete(DeleteWorkspaceRequest request, CancellationToken cancellationToken)
    {
        await deletion.DeleteAsync(request, cancellationToken);
        await HttpContext.SignOutAsync(AuthSetup.SessionScheme);
        Response.Cookies.Delete(AuthSetup.XsrfCookie);
        return NoContent();
    }
}
