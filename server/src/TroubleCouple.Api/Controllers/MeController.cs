using Microsoft.AspNetCore.Mvc;
using TroubleCouple.Api.Auth;
using TroubleCouple.Application.Me;

namespace TroubleCouple.Api.Controllers;

[ApiController]
[Route("api/me")]
public sealed class MeController(MeService me) : ControllerBase
{
    [HttpGet("profile")]
    public async Task<ActionResult<ProfileDto>> GetProfile(CancellationToken ct) =>
        await me.GetProfileAsync(User.UserId(), ct) is { } profile ? profile : NotFound();

    [HttpPut("profile")]
    public Task<ProfileDto> UpdateProfile(UpdateProfileRequest request, CancellationToken ct) => me.UpdateProfileAsync(User.UserId(), request, ct);

    [HttpGet("preferences")]
    public Task<PreferencesDto> GetPreferences(CancellationToken ct) => me.GetPreferencesAsync(User.UserId(), ct);

    [HttpPut("preferences")]
    public Task<PreferencesDto> UpdatePreferences(PreferencesDto request, CancellationToken ct) => me.UpdatePreferencesAsync(User.UserId(), request, ct);

    [HttpGet("notification-preferences")]
    public Task<NotificationPreferencesDto> GetNotifications(CancellationToken ct) => me.GetNotificationPreferencesAsync(User.UserId(), ct);

    [HttpPut("notification-preferences")]
    public Task<NotificationPreferencesDto> UpdateNotifications(UpdateNotificationPreferencesRequest request, CancellationToken ct) =>
        me.UpdateNotificationPreferencesAsync(User.UserId(), request, ct);
}
