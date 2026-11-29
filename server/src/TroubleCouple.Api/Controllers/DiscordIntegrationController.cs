using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using TroubleCouple.Api.Auth;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Authorization;
using TroubleCouple.Application.Discord;
using TroubleCouple.Application.Integrations;
using TroubleCouple.Integrations.Discord;

namespace TroubleCouple.Api.Controllers;

/// <summary>
/// Connect Discord in three browser redirects (api.md §11): authorize <c>identify guilds</c>, choose a server in the hub,
/// add TC Bot to it. The flow's state and the user's short-lived OAuth token live only in a data-protected cookie.
/// </summary>
[ApiController]
[Route("api/integrations/discord")]
[Authorize(Policy = Permissions.IntegrationsManage)]
public sealed class DiscordIntegrationController(
    DiscordConnectService connect, IDataProtectionProvider protection, IOptions<DiscordOptions> options, TimeProvider clock) : ControllerBase
{
    public const long BotPermissions = 1108370254900;
    private const string Cookie = "tc_discord_oauth";
    private const string Settings = "/settings/integrations";
    private static readonly TimeSpan CookieLifetime = TimeSpan.FromMinutes(10);

    private IDataProtector Protector => protection.CreateProtector("TroubleCouple.Discord.Connect.v1");

    [HttpGet("connect")]
    public IActionResult Connect()
    {
        var o = options.Value;
        if (!o.IsConfigured)
        {
            return Failed("not_configured");
        }

        var flow = new Flow(NewState(), "identify", null, null, null, clock.GetUtcNow(), User.UserId());
        Save(flow);
        return Redirect(Authorize(new Dictionary<string, string>
        {
            ["client_id"] = o.ClientId,
            ["response_type"] = "code",
            ["scope"] = "identify guilds",
            ["redirect_uri"] = o.RedirectUri,
            ["state"] = flow.State,
            ["prompt"] = "none",
        }));
    }

    [HttpGet("guilds")]
    public async Task<ActionResult<IReadOnlyList<DiscordGuildChoiceDto>>> Guilds(CancellationToken ct)
    {
        if (Load() is not { UserToken: { } token } flow)
        {
            return Conflict(new ProblemDetails { Status = 409, Title = "The sign-in with Discord expired. Try again." });
        }

        var guilds = await connect.ListGuildsAsync(token, ct);
        Save(flow with { Allowed = [.. guilds.Select(g => g.Id)] });
        return Ok(guilds);
    }

    [HttpGet("install")]
    public async Task<IActionResult> Install([FromQuery] string guildId, CancellationToken ct)
    {
        if (Load() is not { UserToken: { } token } flow)
        {
            return Failed("expired");
        }

        var allowed = flow.Allowed ?? [.. (await connect.ListGuildsAsync(token, ct)).Select(g => g.Id)];
        if (!allowed.Contains(guildId))
        {
            return Failed("not_offered");
        }

        var next = flow with { State = NewState(), Step = "install", GuildId = guildId };
        Save(next);
        var o = options.Value;
        return Redirect(Authorize(new Dictionary<string, string>
        {
            ["client_id"] = o.ClientId,
            ["permissions"] = BotPermissions.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["scope"] = "bot applications.commands",
            ["guild_id"] = guildId,
            ["disable_guild_select"] = "true",
            ["response_type"] = "code",
            ["redirect_uri"] = o.RedirectUri,
            ["state"] = next.State,
        }));
    }

    /// <summary>Discord sends the browser back here after step 1 and after the bot install.</summary>
    [HttpGet("callback")]
    public async Task<IActionResult> Callback([FromQuery] string? code, [FromQuery] string? state, [FromQuery] string? error, [FromQuery(Name = "guild_id")] string? guildId, CancellationToken ct)
    {
        var flow = Load();
        if (flow is null || state is null || !CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(flow.State), System.Text.Encoding.UTF8.GetBytes(state)))
        {
            return Failed("expired");
        }

        if (error is not null || code is null)
        {
            Response.Cookies.Delete(Cookie);
            await connect.RevokeAsync(flow.UserToken, ct);
            return Failed("declined");
        }

        try
        {
            var token = await connect.ExchangeAsync(code, ct);
            if (flow.Step == "identify")
            {
                Save(flow with { State = NewState(), UserToken = token.AccessToken });
                return Redirect($"{Settings}?discord=choose");
            }

            var installed = token.GuildId ?? guildId;
            if (installed is null || installed != flow.GuildId)
            {
                if (installed is not null)
                {
                    await connect.LeaveWrongServerAsync(installed, ct);
                }

                await connect.RevokeAsync(flow.UserToken, ct);
                return Failed("wrong_server");
            }

            await connect.CompleteInstallAsync(installed, User.UserId(), ct);
            Response.Cookies.Delete(Cookie);
            // The user's token was only needed to list servers; end it (review M8).
            await connect.RevokeAsync(flow.UserToken, ct);
            await connect.RevokeAsync(token.AccessToken, ct);
            return Redirect($"{Settings}?discord=connected");
        }
        catch (Exception e) when (e is DiscordApiException or DiscordNotConnectedException)
        {
            Response.Cookies.Delete(Cookie);
            return Failed(e is DiscordNotConnectedException ? "not_configured" : "discord_error");
        }
    }

    [HttpPost("sync")]
    public Task<IntegrationDto> Sync(CancellationToken ct) => connect.SyncAsync(ct);

    [HttpDelete]
    public async Task<IActionResult> Disconnect([FromQuery] bool leaveServer, CancellationToken ct)
    {
        await connect.DisconnectAsync(User.UserId(), leaveServer, ct);
        return NoContent();
    }

    private static string Authorize(Dictionary<string, string> query) =>
        "https://discord.com/oauth2/authorize?" + string.Join('&', query.Select(kv => $"{kv.Key}={Uri.EscapeDataString(kv.Value)}"));

    private static string NewState() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    /// <summary>
    /// Back to Settings with a reason code; the page shows its own sentence for each code, so a crafted link cannot put
    /// text of its choosing in the hub (review M8): not_configured, expired, declined, not_offered, wrong_server, discord_error.
    /// </summary>
    private RedirectResult Failed(string reason) => Redirect($"{Settings}?discord=failed&reason={reason}");

    private void Save(Flow flow) =>
        Response.Cookies.Append(Cookie, Protector.Protect(JsonSerializer.Serialize(flow)), new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            SameSite = SameSiteMode.Lax, // the browser comes back from discord.com with a top-level redirect
            Path = "/api/integrations/discord",
        });

    private Flow? Load()
    {
        if (!Request.Cookies.TryGetValue(Cookie, out var value))
        {
            return null;
        }

        try
        {
            var flow = JsonSerializer.Deserialize<Flow>(Protector.Unprotect(value));
            // The 10 minutes are checked here, not by the cookie's expiry, so the hub's clock decides.
            // The flow belongs to the hub user who started it.
            return flow is not null && clock.GetUtcNow() - flow.StartedAt <= CookieLifetime && flow.UserId == User.UserId() ? flow : null;
        }
        catch (Exception e) when (e is CryptographicException or JsonException)
        {
            return null;
        }
    }

    private sealed record Flow(string State, string Step, string? UserToken, string? GuildId, IReadOnlyList<string>? Allowed, DateTimeOffset StartedAt, Guid UserId);
}
