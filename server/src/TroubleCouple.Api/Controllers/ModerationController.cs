using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TroubleCouple.Api.Auth;
using TroubleCouple.Application.Authorization;
using TroubleCouple.Application.Community;

namespace TroubleCouple.Api.Controllers;

/// <summary>The AutoMod review queue (api.md §8, D11).</summary>
[ApiController]
[Route("api/moderation")]
[Authorize(Policy = Permissions.CommunityRead)]
public sealed class ModerationController(ModerationQueueService queue) : ControllerBase
{
    [HttpGet("queue")]
    public Task<IReadOnlyList<QueueItemDto>> Queue(CancellationToken ct) => queue.ListAsync(ct);

    [HttpGet("queue/count")]
    public Task<QueueCountDto> Count(CancellationToken ct) => queue.CountAsync(ct);

    [HttpPost("queue/{id:guid}/allow")]
    [Authorize(Policy = Permissions.CommunityWrite)]
    public Task<QueueDecisionDto> Allow(Guid id, CancellationToken ct) => queue.AllowAsync(id, User.UserId(), ct);

    [HttpPost("queue/{id:guid}/deny")]
    [Authorize(Policy = Permissions.CommunityWrite)]
    public Task<QueueDecisionDto> Deny(Guid id, CancellationToken ct) => queue.DenyAsync(id, User.UserId(), ct);
}
