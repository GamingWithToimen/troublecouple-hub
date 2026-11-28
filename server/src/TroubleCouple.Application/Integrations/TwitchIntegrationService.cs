using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Common;
using TroubleCouple.Domain.Auditing;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Domain.Outbox;

namespace TroubleCouple.Application.Integrations;

/// <summary>Settings → Integrations → Twitch: check, disconnect with Undo (D16) and restore (api.md §12).</summary>
public sealed class TwitchIntegrationService(IAppDbContext db, ITwitchApi twitch, ITwitchTokens tokens, TimeProvider clock)
{
    /// <summary>"Sync now" and the hourly check Twitch requires (integrations.md §1.4): validate, refresh when expired.</summary>
    public async Task<IntegrationDto> SyncAsync(CancellationToken cancellationToken)
    {
        var integration = await LoadAsync(cancellationToken);
        if (integration.State == IntegrationStates.Connected)
        {
            try
            {
                var check = await twitch.ValidateAsync(cancellationToken);
                if (!check.Valid)
                {
                    await tokens.RefreshAsync(cancellationToken);
                    check = await twitch.ValidateAsync(cancellationToken);
                }

                if (check.Valid)
                {
                    integration = await LoadAsync(cancellationToken);
                    integration.MarkSynced(clock.GetUtcNow());
                    await db.SaveChangesAsync(cancellationToken);
                }
            }
            catch (TwitchNotConnectedException)
            {
                // The token store already put the integration in error with the reason.
            }
        }

        return IntegrationsService.ToDto(await LoadAsync(cancellationToken, tracked: false));
    }

    public async Task DisconnectAsync(Guid userId, CancellationToken cancellationToken)
    {
        var integration = await LoadAsync(cancellationToken);
        var now = clock.GetUtcNow();
        integration.Disconnect();
        db.OutboxMessages.Add(TwitchConnection.Revoke(now));
        db.AuditLog.Add(AuditLogEntry.Record(userId, "integration.disconnected", now, "integration", Providers.Twitch));
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IntegrationDto> RestoreAsync(Guid userId, CancellationToken cancellationToken)
    {
        var integration = await LoadAsync(cancellationToken);
        var waiting = await db.OutboxMessages
            .Where(m => m.Type == TwitchConnection.RevokeType && m.Status == OutboxStatuses.Pending)
            .ToListAsync(cancellationToken);
        if (waiting.Count == 0 || integration.AccessTokenProtected is null)
        {
            throw new ConflictException("Twitch was already disconnected. Connect it again from Settings.");
        }

        db.OutboxMessages.RemoveRange(waiting);
        integration.Restore();
        db.AuditLog.Add(AuditLogEntry.Record(userId, "integration.restored", clock.GetUtcNow(), "integration", Providers.Twitch));
        await db.SaveChangesAsync(cancellationToken);
        return IntegrationsService.ToDto(integration);
    }

    private async Task<Integration> LoadAsync(CancellationToken cancellationToken, bool tracked = true)
    {
        var query = tracked ? db.Integrations : db.Integrations.AsNoTracking();
        return await query.SingleOrDefaultAsync(i => i.Provider == Providers.Twitch, cancellationToken)
            ?? throw new NotFoundException("Twitch is not connected");
    }
}
