using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Common;
using TroubleCouple.Domain.Integrations;

namespace TroubleCouple.Application.Live;

public sealed record CreatedClipDto(string Id, string EditUrl);

/// <summary>
/// Decision D29: "Clip it" in the live console. Twitch clips the last 30 seconds and processes it in the background;
/// the clip reaches Content &amp; Clips with the next clip sync.
/// </summary>
public sealed class LiveClipService(IAppDbContext db, ITwitchApi twitch, LiveTracker tracker)
{
    public const string Scope = "clips:edit";

    public async Task<CreatedClipDto> ClipAsync(CancellationToken cancellationToken)
    {
        if (tracker.Current is null)
        {
            throw new ConflictException("You can only clip while you are live.");
        }

        // Checked here, because Twitch answers a missing scope with 401 and that would mark the whole connection expired.
        var scopes = await db.Integrations.Where(i => i.Provider == Providers.Twitch).Select(i => i.Scopes).FirstOrDefaultAsync(cancellationToken);
        if (scopes is null || !scopes.Contains(Scope))
        {
            throw new ConflictException("Twitch needs one more permission to make clips. Sign out and sign in again with Twitch.");
        }

        try
        {
            var clip = await twitch.CreateClipAsync(cancellationToken);
            return new CreatedClipDto(clip.Id, clip.EditUrl);
        }
        catch (TwitchNotConnectedException)
        {
            throw new ConflictException("Twitch is not connected. Reconnect it in Settings to make clips.");
        }
        catch (TwitchApiException e) when (!e.IsTransient)
        {
            throw new ConflictException($"Twitch did not make the clip: {e.Message}");
        }
        catch (TwitchApiException)
        {
            throw new ConflictException("Twitch did not answer. Try again in a moment.");
        }
    }
}
