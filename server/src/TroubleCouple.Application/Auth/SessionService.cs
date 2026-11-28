using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Authorization;
using TroubleCouple.Domain.Integrations;

namespace TroubleCouple.Application.Auth;

public sealed record SessionDto(SessionUserDto User, IReadOnlyCollection<string> Permissions, SessionIntegrationsDto Integrations);

public sealed record SessionUserDto(Guid Id, string DisplayName, string? TwitchLogin, string? AvatarUrl, string TeamRole);

public sealed record SessionIntegrationsDto(string Twitch, string Discord);

/// <summary>GET /api/auth/session: who is signed in, what they may do, and the setup state (api.md §2).</summary>
public sealed class SessionService(IHubUsers users, IAppDbContext db)
{
    public async Task<SessionDto?> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return null;
        }

        var states = await db.Integrations.AsNoTracking().ToDictionaryAsync(i => i.Provider, i => i.State, cancellationToken);
        string State(string provider) => states.GetValueOrDefault(provider, IntegrationStates.Disconnected);

        return new SessionDto(
            new SessionUserDto(user.Id, user.DisplayName, user.TwitchLogin, user.AvatarUrl, user.TeamRole),
            RolePermissions.For(user.TeamRole, []),
            new SessionIntegrationsDto(State(Providers.Twitch), State(Providers.Discord)));
    }
}
