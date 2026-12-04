using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Integrations;

namespace TroubleCouple.Application.Integrations;

public sealed record IntegrationDto(
    string Provider, string State, string? AccountName, DateTimeOffset? ConnectedAt, int PermissionCount, string? LastErrorMessage, DateTimeOffset? LastSyncAt = null);

/// <summary>GET /api/integrations: every card on Settings → Integrations, including the ones that are not available (api.md §12).</summary>
public sealed class IntegrationsService(IAppDbContext db)
{
    public async Task<IReadOnlyList<IntegrationDto>> ListAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Integrations.AsNoTracking().ToDictionaryAsync(i => i.Provider, cancellationToken);
        IntegrationDto Row(string provider)
        {
            var i = rows.GetValueOrDefault(provider);
            return i is null ? new IntegrationDto(provider, IntegrationStates.Disconnected, null, null, 0, null) : ToDto(i);
        }

        return
        [
            Row(Providers.Twitch),
            Row(Providers.Discord),
            // YouTube upload is "coming later" (D4b); Kick is planned for 2027. Neither has a row. StreamElements was dropped (D4b, 4 Dec 2026).
            new IntegrationDto(Providers.YouTube, "unavailable", null, null, 0, null),
            new IntegrationDto("kick", "unavailable", null, null, 0, null),
        ];
    }

    /// <summary>TC Bot asks for 13 permissions (integrations.md §2.2); Twitch counts its scopes.</summary>
    public const int DiscordPermissionCount = 13;

    public static IntegrationDto ToDto(Integration i) =>
        new(i.Provider, i.State, i.ExternalAccountName, i.ConnectedAt, i.Provider == Providers.Discord ? DiscordPermissionCount : i.Scopes.Count, i.LastErrorMessage, i.LastSyncAt);
}
