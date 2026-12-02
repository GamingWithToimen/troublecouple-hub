using Microsoft.AspNetCore.Mvc;
using TroubleCouple.Api.Auth;
using TroubleCouple.Application.Search;

namespace TroubleCouple.Api.Controllers;

[ApiController]
[Route("api/search")]
public sealed class SearchController(SearchService search) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<SearchResultDto>> Search([FromQuery] string? q, CancellationToken ct) =>
        search.SearchAsync(q, permission => User.HasClaim(AuthSetup.PermissionClaim, permission), ct);
}
