using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Api.Auth;
using TroubleCouple.Application.Authorization;
using TroubleCouple.Application.Clips;
using TroubleCouple.Domain.Clips;

namespace TroubleCouple.Api.Controllers;

/// <summary>Content &amp; Clips (api.md §7). Sharing to Discord arrives with the Discord phase.</summary>
[ApiController]
[Route("api/clips")]
[Authorize(Policy = Permissions.ClipsRead)]
public sealed class ClipsController(ClipService clips, ClipUploadService uploads, IMediaStore media, TroubleCouple.Application.Discord.DiscordNotificationService discord, TroubleCouple.Application.Abstractions.IAppDbContext db) : ControllerBase
{
    /// <summary>Above the largest upload (500 MB) plus the multipart overhead; the exact limit is checked by the service.</summary>
    private const long MaxRequestBytes = 520L * 1024 * 1024;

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

    /// <summary>Decision D31: upload one mp4 (the service checks the configured limit, 500 MB by default).</summary>
    [HttpPost("upload")]
    [Authorize(Policy = Permissions.ClipsWrite)]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    public async Task<IActionResult> Upload(IFormFile file, [FromForm] string? title, CancellationToken ct)
    {
        var clip = await uploads.UploadAsync(file.OpenReadStream, file.Length, file.FileName, title, User.Identity?.Name ?? "TroubleCouple", ct);
        return Created(clip.Url, clip);
    }

    /// <summary>Removes an uploaded clip and its file (D31); Twitch clips answer 409.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = Permissions.ClipsWrite)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await uploads.DeleteAsync(id, ct);
        return NoContent();
    }

    /// <summary>Plays an uploaded clip; range requests let the browser seek.</summary>
    [HttpGet("{id:guid}/media")]
    public async Task<IActionResult> Media(Guid id, CancellationToken ct)
    {
        var isUpload = await db.Clips.AnyAsync(c => c.Id == id && c.Kind == ClipKinds.Upload, ct);
        return isUpload && media.PathOf(id) is { } path ? PhysicalFile(path, "video/mp4", enableRangeProcessing: true) : NotFound();
    }

    /// <summary>Share to Discord: TC Bot posts the clip in the clip channel (uploads attach the file, D31).</summary>
    [HttpPost("{id:guid}/share")]
    [Authorize(Policy = Permissions.ClipsWrite)]
    public async Task<IActionResult> Share(Guid id, CancellationToken ct) =>
        Accepted(new { channel = await discord.ShareAsync(id, User.UserId(), ct) });

    [HttpPost("import")]
    [Authorize(Policy = Permissions.ClipsWrite)]
    public Task<ClipSyncResult> Import(CancellationToken ct) => clips.ImportAsync(ct);

    [HttpPost("sync")]
    [Authorize(Policy = Permissions.ClipsWrite)]
    public Task<ClipSyncResult> Sync(CancellationToken ct) => clips.SyncAsync(ct);
}
