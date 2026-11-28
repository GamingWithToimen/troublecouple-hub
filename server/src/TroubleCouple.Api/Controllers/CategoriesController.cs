using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TroubleCouple.Application.Authorization;
using TroubleCouple.Application.Streams;

namespace TroubleCouple.Api.Controllers;

[ApiController]
[Route("api/categories")]
[Authorize(Policy = Permissions.StreamsRead)]
public sealed class CategoriesController(CategoryService categories) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<CategoryDto>> Search([FromQuery] string? q, CancellationToken ct) => categories.SearchAsync(q, ct);
}
