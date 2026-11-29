using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using TroubleCouple.Api.Auth;
using TroubleCouple.Application.Authorization;
using TroubleCouple.Application.Clips;
using TroubleCouple.Application.Live;
using TroubleCouple.Application.Streams;

namespace TroubleCouple.Api.Controllers;

[ApiController]
[Route("api/streams")]
[Authorize(Policy = Permissions.StreamsRead)]
public sealed class StreamsController(StreamService streams, TwitchImportService import, CsvImportService csv, VodClipService vodClips) : ControllerBase
{
    [HttpGet]
    public Task<CalendarDto> Range([FromQuery] string? from, [FromQuery] string? to, CancellationToken ct) => streams.GetRangeAsync(from, to, ct);

    [HttpGet("upcoming")]
    public Task<IReadOnlyList<StreamDto>> Upcoming(CancellationToken ct) => streams.GetUpcomingAsync(ct);

    [HttpGet("past")]
    public Task<PastPageDto> Past([FromQuery] int page = 1, CancellationToken ct = default) => streams.GetPastAsync(page, ct);

    [HttpGet("{id:guid}")]
    public async Task<StreamDto> Get(Guid id, CancellationToken ct) => WithEtag(await streams.GetAsync(id, ct));

    [HttpPost]
    [Authorize(Policy = Permissions.StreamsWrite)]
    public async Task<IActionResult> Create(StreamRequest request, CancellationToken ct)
    {
        var stream = WithEtag(await streams.CreateAsync(request, User.UserId(), ct));
        return Created($"/api/streams/{stream.Id}", stream);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = Permissions.StreamsWrite)]
    public async Task<StreamDto> Update(Guid id, StreamRequest request, CancellationToken ct) =>
        WithEtag(await streams.UpdateAsync(id, request, Request.Headers.IfMatch.FirstOrDefault(), ct));

    [HttpPost("{id:guid}/publish")]
    [Authorize(Policy = Permissions.StreamsWrite)]
    public async Task<StreamDto> Publish(Guid id, CancellationToken ct) => WithEtag(await streams.PublishAsync(id, ct));

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = Permissions.StreamsWrite)]
    public async Task<StreamDto> Cancel(Guid id, CancelRequest request, CancellationToken ct) => WithEtag(await streams.CancelAsync(id, request, ct));

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = Permissions.StreamsWrite)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await streams.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/restore")]
    [Authorize(Policy = Permissions.StreamsWrite)]
    public async Task<StreamDto> Restore(Guid id, CancellationToken ct) => WithEtag(await streams.RestoreAsync(id, ct));

    [HttpPost("{id:guid}/sync")]
    [Authorize(Policy = Permissions.StreamsWrite)]
    public async Task<StreamDto> Sync(Guid id, CancellationToken ct) => WithEtag(await streams.RetrySyncAsync(id, ct));

    /// <summary>Decision D27: past broadcasts Twitch still keeps become ended streams.</summary>
    [HttpPost("import")]
    [Authorize(Policy = Permissions.StreamsWrite)]
    public Task<ImportResultDto> Import(CancellationToken ct) => import.ImportAsync(User.UserId(), ct);

    /// <summary>Decisions D27 and D28: the Creator Dashboard "by day" CSV gives past streams Twitch's numbers.</summary>
    [HttpPost("import-csv")]
    [Authorize(Policy = Permissions.StreamsWrite)]
    [RequestSizeLimit(2 * CsvImportService.MaxBytes)]
    public async Task<CsvImportResultDto> ImportCsv(IFormFile file, CancellationToken ct)
    {
        await using var content = file.OpenReadStream();
        return await csv.ImportAsync(content, file.Length, User.UserId(), ct);
    }

    /// <summary>Decision D30: clip a moment of an ended stream from its Twitch recording.</summary>
    [HttpPost("{id:guid}/clip")]
    [Authorize(Policy = Permissions.ClipsWrite)]
    public Task<CreatedClipDto> Clip(Guid id, VodClipRequest request, CancellationToken ct) => vodClips.ClipAsync(id, request, ct);

    private StreamDto WithEtag(StreamDto stream)
    {
        Response.Headers[HeaderNames.ETag] = $"\"{stream.Etag}\"";
        return stream;
    }
}
