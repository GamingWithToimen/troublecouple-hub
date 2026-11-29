using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TroubleCouple.Api.Hubs;
using TroubleCouple.Application.Authorization;
using TroubleCouple.Application.Live;

namespace TroubleCouple.Api.Controllers;

/// <summary>The console's starting point; afterwards SignalR keeps it current.</summary>
[ApiController]
[Route("api/live")]
[Authorize(Policy = Permissions.StreamsRead)]
public sealed class LiveController(LiveTracker tracker, LiveClipService clips) : ControllerBase
{
    [HttpGet]
    public LiveStatsDto Get() => LiveStatsDto.From(tracker.Current, tracker.LastChatPerMinute);

    /// <summary>Decision D29: clip the last 30 seconds of the live stream.</summary>
    [HttpPost("clip")]
    [Authorize(Policy = Permissions.ClipsWrite)]
    public Task<CreatedClipDto> Clip(CancellationToken ct) => clips.ClipAsync(ct);
}
