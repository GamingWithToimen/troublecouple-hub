using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Clips;
using TroubleCouple.Application.Common;
using TroubleCouple.Domain.Integrations;

namespace TroubleCouple.Application.Workspaces;

public sealed record DeleteWorkspaceRequest(string? ConfirmName);

/// <summary>
/// Delete workspace (Phase 11, owner's decision 4 Dec 2026): all hub data and uploaded clips go, the Twitch token is
/// revoked and TC Bot leaves the Discord server. The data goes first; Twitch and Discord are told afterwards, and a
/// failure there is logged, not shown, because the hub data is already gone. Nothing changes on Twitch or Discord
/// themselves. Last night's backup can still bring the workspace back (docs/deploy.md).
/// </summary>
public sealed partial class WorkspaceDeletionService(
    IAppDbContext db, IWorkspaceWipe wipe, IMediaStore media, ITwitchApi twitch, IDiscordApi discord, ITokenProtector protector,
    ILogger<WorkspaceDeletionService> logger)
{
    public const string ConfirmMessage = "Type the workspace name to confirm.";

    public async Task DeleteAsync(DeleteWorkspaceRequest request, CancellationToken ct)
    {
        var name = await db.Workspaces.Select(w => w.Name).SingleAsync(ct);
        if (!string.Equals(request.ConfirmName?.Trim(), name, StringComparison.Ordinal))
        {
            throw new ValidationException(new Dictionary<string, string[]> { ["confirmName"] = [ConfirmMessage] });
        }

        var integrations = await db.Integrations.AsNoTracking().ToDictionaryAsync(i => i.Provider, ct);
        var twitchToken = integrations.GetValueOrDefault(Providers.Twitch)?.AccessTokenProtected;
        var guildId = integrations.GetValueOrDefault(Providers.Discord)?.ExternalAccountId;

        await wipe.WipeAsync(ct);
        media.DeleteAll();

        if (twitchToken is not null)
        {
            try
            {
                await twitch.RevokeAsync(protector.Unprotect(twitchToken), ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogRevokeFailed(e);
            }
        }

        if (guildId is not null)
        {
            try
            {
                await discord.LeaveGuildAsync(guildId, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogLeaveFailed(e);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Workspace deleted, but Twitch did not revoke the token; it expires on its own or can be removed under Twitch Connections")]
    private partial void LogRevokeFailed(Exception error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Workspace deleted, but TC Bot could not leave the Discord server; remove it in Discord")]
    private partial void LogLeaveFailed(Exception error);
}
