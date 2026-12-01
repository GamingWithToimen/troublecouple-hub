using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TroubleCouple.Api.Auth;
using TroubleCouple.Application.Authorization;
using TroubleCouple.Application.Discord;

namespace TroubleCouple.Api.Controllers;

/// <summary>The Discord page (api.md §9).</summary>
[ApiController]
[Route("api/discord")]
[Authorize(Policy = Permissions.DiscordRead)]
public sealed class DiscordController(DiscordService discord, DiscordNotificationService notifications, DiscordAnnouncementService announcements, DiscordModerationService moderation) : ControllerBase
{
    /// <summary>Posting to Discord: 10 per minute per user (api.md §1).</summary>
    public const string DiscordPostLimit = "discord-post";

    [HttpGet("server")]
    public Task<DiscordServerDto> Server(CancellationToken ct) => discord.ServerAsync(ct);

    [HttpGet("activity")]
    public Task<DiscordActivityDto> Activity([FromQuery] int days = 14, CancellationToken ct = default) => discord.ActivityAsync(days, ct);

    [HttpGet("channels")]
    public Task<IReadOnlyList<DiscordChannelGroupDto>> Channels(CancellationToken ct) => discord.ChannelsAsync(ct);

    [HttpGet("messages/recent")]
    public Task<IReadOnlyList<DiscordRecentMessageDto>> Recent(CancellationToken ct) => discord.RecentAsync(ct);

    [HttpGet("roles")]
    public Task<IReadOnlyList<DiscordRoleDto>> Roles(CancellationToken ct) => discord.RolesAsync(ct);

    [HttpPost("roles")]
    [Authorize(Policy = Permissions.DiscordWrite)]
    public async Task<IActionResult> CreateRole(DiscordRoleRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await discord.CreateRoleAsync(request, User.UserId(), ct));

    [HttpPut("roles/{id}")]
    [Authorize(Policy = Permissions.DiscordWrite)]
    public Task<DiscordRoleDto> SaveRole(string id, DiscordRoleRequest request, CancellationToken ct) => discord.SaveRoleAsync(id, request, User.UserId(), ct);

    [HttpDelete("roles/{id}")]
    [Authorize(Policy = Permissions.DiscordWrite)]
    public async Task<IActionResult> DeleteRole(string id, CancellationToken ct)
    {
        await discord.DeleteRoleAsync(id, User.UserId(), ct);
        return NoContent();
    }

    [HttpGet("notifications")]
    public Task<DiscordNotificationsDto> Notifications(CancellationToken ct) => notifications.GetAsync(ct);

    [HttpPut("notifications")]
    [Authorize(Policy = Permissions.DiscordWrite)]
    public Task<DiscordNotificationsDto> SaveNotifications(DiscordNotificationsRequest request, CancellationToken ct) => notifications.SaveAsync(request, User.UserId(), ct);

    /// <summary>Send test: posts the (unsaved) template in the bot log channel.</summary>
    [HttpPost("notifications/test")]
    [Authorize(Policy = Permissions.DiscordWrite)]
    public async Task<IActionResult> Test(DiscordTestRequest request, CancellationToken ct) => Accepted(await notifications.TestAsync(request, ct));

    /// <summary>Posts an announcement; the Idempotency-Key header makes a double submit harmless.</summary>
    [HttpPost("announcements")]
    [Authorize(Policy = Permissions.DiscordWrite)]
    [EnableRateLimiting(DiscordPostLimit)]
    public async Task<IActionResult> Announce(DiscordAnnouncementRequest request, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CancellationToken ct) =>
        Accepted(await announcements.PostAsync(request, User.UserId(), idempotencyKey, ct));

    [HttpGet("moderation")]
    public Task<DiscordModerationDto> Moderation(CancellationToken ct) => moderation.GetAsync(ct);

    [HttpPut("moderation")]
    [Authorize(Policy = Permissions.DiscordWrite)]
    public Task<DiscordModerationDto> SaveModeration(DiscordModerationDto request, CancellationToken ct) => moderation.SaveAsync(request, User.UserId(), ct);

    [HttpGet("bot")]
    public Task<DiscordBotDto> Bot(CancellationToken ct) => discord.BotAsync(ct);

    [HttpPatch("bot/modules")]
    [Authorize(Policy = Permissions.DiscordWrite)]
    public Task<DiscordBotDto> Modules(DiscordModulesRequest request, CancellationToken ct) => discord.SetModulesAsync(request, User.UserId(), ct);

    [HttpPost("bot/restart")]
    [Authorize(Policy = Permissions.DiscordWrite)]
    public async Task<IActionResult> Restart(CancellationToken ct)
    {
        await discord.RestartAsync(User.UserId(), ct);
        return Accepted();
    }

    [HttpGet("bot/logs")]
    public Task<IReadOnlyList<DiscordLogDto>> Logs([FromQuery] int limit = 20, CancellationToken ct = default) => discord.LogsAsync(limit, ct);
}
