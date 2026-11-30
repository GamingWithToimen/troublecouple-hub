using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TroubleCouple.Api.Auth;
using TroubleCouple.Application.Authorization;
using TroubleCouple.Application.Community;

namespace TroubleCouple.Api.Controllers;

/// <summary>Community KPIs, moderation tiles and the activity feed (api.md §8).</summary>
[ApiController]
[Authorize(Policy = Permissions.CommunityRead)]
public sealed class CommunityController(CommunitySummaryService summary) : ControllerBase
{
    [HttpGet("api/community/summary")]
    public Task<CommunitySummaryDto> Summary(CancellationToken ct) => summary.SummaryAsync(ct);

    [HttpGet("api/moderation/summary")]
    public Task<ModerationSummaryDto> Moderation([FromQuery] int days = 7, CancellationToken ct = default) => summary.ModerationAsync(days, ct);

    [HttpGet("api/activity")]
    public Task<IReadOnlyList<ActivityDto>> Activity([FromQuery] int limit = 10, CancellationToken ct = default) => summary.ActivityAsync(limit, ct);
}

/// <summary>Community events (api.md §8).</summary>
[ApiController]
[Route("api/events")]
[Authorize]
public sealed class EventsController(CommunityEventService events) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<CommunityEventDto>> Upcoming([FromQuery] DateTimeOffset? from, CancellationToken ct) => events.UpcomingAsync(from, ct);

    [HttpPost]
    [Authorize(Policy = Permissions.CommunityWrite)]
    public async Task<IActionResult> Create(CreateEventRequest request, CancellationToken ct)
    {
        var created = await events.CreateAsync(request, User.UserId(), ct);
        return Created($"/api/events/{created.Id}", created);
    }
}
