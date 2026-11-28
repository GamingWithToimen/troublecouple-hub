using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TroubleCouple.Application.Authorization;
using TroubleCouple.Application.Clips;

namespace TroubleCouple.Api.Controllers;

/// <summary>Content &amp; Clips (api.md §7). Sharing to Discord arrives with the Discord phase.</summary>
[ApiController]
[Route("api/clips")]
[Authorize(Policy = Permissions.ClipsRead)]
public sealed class ClipsController(ClipService clips) : ControllerBase
{
    [HttpGet]
    public Task<ClipPageDto> List([FromQuery] string? q, [FromQuery] string? type, [FromQuery] string? game, [FromQuery] string? status, [FromQuery] string? sort, [FromQuery] int page = 1, CancellationToken ct = default) =>
        clips.ListAsync(new ClipQuery(q, type, game, status, sort, page), ct);

    [HttpGet("to-review")]
    public Task<ToReviewDto> ToReview(CancellationToken ct) => clips.ToReviewAsync(ct);

    [HttpGet("{id:guid}")]
    public Task<ClipDto> Get(Guid id, CancellationToken ct) => clips.GetAsync(id, ct);

    [HttpPatch("{id:guid}")]
    [Authorize(Policy = Permissions.ClipsWrite)]
    public Task<ClipDto> SetStatus(Guid id, ClipStatusRequest request, CancellationToken ct) => clips.SetStatusAsync(id, request, ct);

    [HttpPost("import")]
    [Authorize(Policy = Permissions.ClipsWrite)]
    public Task<ClipSyncResult> Import(CancellationToken ct) => clips.ImportAsync(ct);

    [HttpPost("sync")]
    [Authorize(Policy = Permissions.ClipsWrite)]
    public Task<ClipSyncResult> Sync(CancellationToken ct) => clips.SyncAsync(ct);
}
