using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TroubleCouple.Api.Auth;
using TroubleCouple.Application.Authorization;
using TroubleCouple.Application.Discord;

namespace TroubleCouple.Api.Controllers;

/// <summary>The Discord page (api.md §9).</summary>
[ApiController]
[Route("api/discord")]
[Authorize(Policy = Permissions.DiscordRead)]
public sealed class DiscordController(DiscordService discord, DiscordNotificationService notifications) : ControllerBase
{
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

    [HttpGet("notifications")]
    public Task<DiscordNotificationsDto> Notifications(CancellationToken ct) => notifications.GetAsync(ct);

    [HttpPut("notifications")]
    [Authorize(Policy = Permissions.DiscordWrite)]
    public Task<DiscordNotificationsDto> SaveNotifications(DiscordNotificationsRequest request, CancellationToken ct) => notifications.SaveAsync(request, User.UserId(), ct);

    /// <summary>Send test: posts the (unsaved) template in the bot log channel.</summary>
    [HttpPost("notifications/test")]
    [Authorize(Policy = Permissions.DiscordWrite)]
    public async Task<IActionResult> Test(DiscordTestRequest request, CancellationToken ct) => Accepted(await notifications.TestAsync(request, ct));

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
