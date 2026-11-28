using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Domain.Outbox;

namespace TroubleCouple.Application.Integrations;

public static class TwitchConnection
{
    public const string RevokeType = "twitch.token.revoke";

    /// <summary>Disconnect revokes the token only after the 7-second Undo window (decision D16).</summary>
    public static OutboxMessage Revoke(DateTimeOffset now) => OutboxMessage.Create(RevokeType, "integration", null, "{}", now, TimeSpan.FromSeconds(7));
}

public sealed class TwitchRevokeHandler(IAppDbContext db, ITwitchApi twitch, ITokenProtector protector) : IOutboxHandler
{
    public string Type => TwitchConnection.RevokeType;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var integration = await db.Integrations.SingleOrDefaultAsync(i => i.Provider == Providers.Twitch, cancellationToken);
        if (integration is not { State: IntegrationStates.Disconnected, AccessTokenProtected: not null })
        {
            return; // Restored, or nothing left to revoke.
        }

        await twitch.RevokeAsync(protector.Unprotect(integration.AccessTokenProtected), cancellationToken);
        integration.ClearTokens();
        await db.SaveChangesAsync(cancellationToken);
    }
}
