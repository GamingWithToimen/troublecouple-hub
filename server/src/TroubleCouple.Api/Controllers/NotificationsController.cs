using Microsoft.AspNetCore.Mvc;
using TroubleCouple.Api.Auth;
using TroubleCouple.Application.Notifications;

namespace TroubleCouple.Api.Controllers;

/// <summary>The signed-in user's bell (api.md §4).</summary>
[ApiController]
[Route("api/notifications")]
public sealed class NotificationsController(NotificationService notifications) : ControllerBase
{
    [HttpGet]
    public Task<NotificationPageDto> List([FromQuery] int page = 1, CancellationToken ct = default) => notifications.ListAsync(User.UserId(), page, ct);

    [HttpPost("read-all")]
    public async Task<IActionResult> ReadAll(CancellationToken ct)
    {
        await notifications.ReadAllAsync(User.UserId(), ct);
        return NoContent();
    }
}
