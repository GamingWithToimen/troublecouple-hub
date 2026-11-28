using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Integrations;

namespace TroubleCouple.Integrations.Twitch;

/// <summary>Reads, refreshes and invalidates the broadcaster token stored on the twitch integration (D24).</summary>
public sealed class TwitchTokenStore(IAppDbContext db, ITokenProtector protector, IHttpClientFactory httpClients, IOptions<TwitchOptions> options, TimeProvider clock) : ITwitchTokens
{
    public const string IdentityClient = "TwitchIdentity";
    private const string Expired = "Twitch sign-in expired";

    public async Task<TwitchCredentials> GetAsync(CancellationToken cancellationToken)
    {
        var twitch = await LoadAsync(cancellationToken);
        if (twitch is not { State: IntegrationStates.Connected, AccessTokenProtected: not null, ExternalAccountId: not null })
        {
            throw new TwitchNotConnectedException(twitch?.State == IntegrationStates.Error ? twitch.LastErrorMessage ?? Expired : "Twitch is not connected");
        }

        return new TwitchCredentials(twitch.ExternalAccountId, protector.Unprotect(twitch.AccessTokenProtected));
    }

    public async Task<TwitchCredentials> RefreshAsync(CancellationToken cancellationToken)
    {
        var twitch = await LoadAsync(cancellationToken);
        if (twitch?.RefreshTokenProtected is null || twitch.ExternalAccountId is null)
        {
            await MarkInvalidAsync(Expired, cancellationToken);
            throw new TwitchNotConnectedException(Expired);
        }

        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = protector.Unprotect(twitch.RefreshTokenProtected),
            ["client_id"] = options.Value.ClientId,
            ["client_secret"] = options.Value.ClientSecret,
        });
        using var response = await httpClients.CreateClient(IdentityClient).PostAsync(new Uri("https://id.twitch.tv/oauth2/token"), content, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            // 400/401: the refresh token is revoked or the app secret changed. Anything else is worth retrying later.
            if ((int)response.StatusCode is 400 or 401)
            {
                await MarkInvalidAsync(Expired, cancellationToken);
                throw new TwitchNotConnectedException(Expired);
            }

            throw new TwitchApiException((int)response.StatusCode, "Could not refresh the Twitch token");
        }

        var body = (await response.Content.ReadFromJsonAsync<TokenJson>(cancellationToken))!;
        twitch.ReplaceTokens(protector.Protect(body.AccessToken), body.RefreshToken is null ? null : protector.Protect(body.RefreshToken), clock.GetUtcNow().AddSeconds(body.ExpiresIn));
        await db.SaveChangesAsync(cancellationToken);
        return new TwitchCredentials(twitch.ExternalAccountId, body.AccessToken);
    }

    public async Task MarkInvalidAsync(string message, CancellationToken cancellationToken)
    {
        var twitch = await LoadAsync(cancellationToken);
        if (twitch is null)
        {
            return;
        }

        twitch.MarkError("token_invalid", message);
        await db.SaveChangesAsync(cancellationToken);
    }

    private Task<Integration?> LoadAsync(CancellationToken cancellationToken) =>
        db.Integrations.SingleOrDefaultAsync(i => i.Provider == Providers.Twitch, cancellationToken);

    private sealed record TokenJson(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("refresh_token")] string? RefreshToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);
}
