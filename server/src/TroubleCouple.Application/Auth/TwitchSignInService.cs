using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Auditing;
using TroubleCouple.Domain.Integrations;

namespace TroubleCouple.Application.Auth;

/// <summary>
/// Completes a Twitch sign-in (decision D2c): only the configured channel account may enter; signing in also connects
/// the channel, so the broadcaster tokens are stored encrypted (D24). Every outcome is audited.
/// </summary>
public sealed class TwitchSignInService(
    IHubUsers users,
    IAppDbContext db,
    ITokenProtector tokens,
    IOptions<BootstrapOptions> bootstrap,
    TimeProvider clock)
{
    public async Task<SignInResult> CompleteAsync(TwitchLogin login, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var ownerId = bootstrap.Value.OwnerTwitchUserId;

        if (string.IsNullOrWhiteSpace(ownerId) || !string.Equals(login.TwitchUserId, ownerId, StringComparison.Ordinal))
        {
            db.AuditLog.Add(AuditLogEntry.Record(null, "auth.sign_in_refused", now, "twitch_user", login.TwitchUserId, Details(new { login.Login })));
            await db.SaveChangesAsync(cancellationToken);
            return new SignInResult(SignInOutcome.Refused, null);
        }

        var user = await users.FindByTwitchIdAsync(login.TwitchUserId, cancellationToken);
        var first = user is null;
        user ??= await users.CreateOwnerAsync(login, cancellationToken);
        await users.RecordSignInAsync(user.Id, login, now, cancellationToken);

        var twitch = await db.Integrations.SingleOrDefaultAsync(i => i.Provider == Providers.Twitch, cancellationToken);
        if (twitch is null)
        {
            twitch = Integration.Create(Providers.Twitch);
            db.Integrations.Add(twitch);
        }

        twitch.Connect(
            login.TwitchUserId,
            login.Login,
            login.Scopes,
            tokens.Protect(login.AccessToken),
            login.RefreshToken is null ? null : tokens.Protect(login.RefreshToken),
            login.ExpiresAt,
            user.Id,
            now);

        if (await db.Workspaces.FirstOrDefaultAsync(cancellationToken) is { } workspace && !string.IsNullOrEmpty(login.Login))
        {
            workspace.UseTwitchChannel(login.Login);
        }

        db.AuditLog.Add(AuditLogEntry.Record(user.Id, "auth.signed_in", now, "user", user.Id.ToString()));
        db.AuditLog.Add(AuditLogEntry.Record(user.Id, "integration.connected", now, "integration", Providers.Twitch, Details(new { login.Login, scopes = login.Scopes.Count })));
        await db.SaveChangesAsync(cancellationToken);

        return new SignInResult(first ? SignInOutcome.FirstSignIn : SignInOutcome.SignedIn, user.Id);
    }

    public async Task RecordSignOutAsync(Guid userId, CancellationToken cancellationToken)
    {
        db.AuditLog.Add(AuditLogEntry.Record(userId, "auth.signed_out", clock.GetUtcNow(), "user", userId.ToString()));
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string Details(object value) => JsonSerializer.Serialize(value);
}
