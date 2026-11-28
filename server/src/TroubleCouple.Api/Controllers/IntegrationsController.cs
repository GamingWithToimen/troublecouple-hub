using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TroubleCouple.Api.Auth;
using TroubleCouple.Application.Authorization;
using TroubleCouple.Application.Integrations;

namespace TroubleCouple.Api.Controllers;

[ApiController]
[Route("api/integrations")]
public sealed class IntegrationsController(IntegrationsService integrations, TwitchIntegrationService twitch) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<IntegrationDto>> List(CancellationToken ct) => integrations.ListAsync(ct);

    /// <summary>Reconnect: the same Twitch flow as sign-in (D2c), which stores the new broadcaster token.</summary>
    [HttpGet("twitch/connect")]
    [Authorize(Policy = Permissions.IntegrationsManage)]
    public IActionResult Connect() => Redirect("/api/auth/login/twitch?returnUrl=" + Uri.EscapeDataString("/settings/integrations"));

    [HttpPost("twitch/sync")]
    [Authorize(Policy = Permissions.IntegrationsManage)]
    public Task<IntegrationDto> Sync(CancellationToken ct) => twitch.SyncAsync(ct);

    [HttpDelete("twitch")]
    [Authorize(Policy = Permissions.IntegrationsManage)]
    public async Task<IActionResult> Disconnect(CancellationToken ct)
    {
        await twitch.DisconnectAsync(User.UserId(), ct);
        return NoContent();
    }

    [HttpPost("twitch/restore")]
    [Authorize(Policy = Permissions.IntegrationsManage)]
    public Task<IntegrationDto> Restore(CancellationToken ct) => twitch.RestoreAsync(User.UserId(), ct);
}
