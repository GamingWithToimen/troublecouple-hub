using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Common;
using TroubleCouple.Application.Live;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Clips;

/// <param name="End">Where the clip ends, counted from the start of the stream: "h:mm:ss" or "m:ss".</param>
/// <param name="Duration">5–60 seconds; 30 when left out.</param>
public sealed record VodClipRequest(string? End, double? Duration, string? Title);

/// <summary>
/// Decision D30: "Clip from VOD" on an ended stream, with Twitch's Create Clip From VOD (open beta). The hub finds the
/// recording that covers the chosen moment, so a restarted stream joined under D28 still works.
/// </summary>
public sealed partial class VodClipService(IAppDbContext db, ITwitchApi twitch)
{
    public const string Scope = "channel:manage:clips";
    private const int MaxTitle = 140;

    public async Task<CreatedClipDto> ClipAsync(Guid streamId, VodClipRequest request, CancellationToken cancellationToken)
    {
        var stream = await db.Streams.AsNoTracking().SingleOrDefaultAsync(s => s.Id == streamId && s.DeletedAt == null, cancellationToken)
            ?? throw new NotFoundException("Stream not found");
        if (stream.Status != BroadcastStatuses.Ended)
        {
            throw new ConflictException("Only a stream that has ended can be clipped from its recording.");
        }

        var start = stream.ActualStartedAt ?? stream.StartsAt;
        var length = (stream.ActualEndedAt ?? start.AddMinutes(stream.DurationMin)) - start;
        var (end, duration, title) = Validate(request, length);

        var scopes = await db.Integrations.Where(i => i.Provider == Providers.Twitch).Select(i => i.Scopes).FirstOrDefaultAsync(cancellationToken);
        if (scopes is null || !scopes.Contains(Scope))
        {
            throw new ConflictException("Twitch needs one more permission to make clips. Sign out and sign in again with Twitch.");
        }

        try
        {
            var moment = start + end;
            var recording = (await twitch.GetPastBroadcastsAsync(cancellationToken)).FirstOrDefault(v => v.StartedAt <= moment && moment <= v.StartedAt + v.Length)
                ?? throw new ConflictException("Twitch no longer has the recording of that moment. Past broadcasts are kept for 14 days.");
            var offset = (int)Math.Floor((moment - recording.StartedAt).TotalSeconds);
            if (offset < duration)
            {
                throw new ConflictException("That moment is right at the start of a recording. Choose a later end or a shorter clip.");
            }

            var clip = await twitch.CreateClipFromVodAsync(recording.VideoId, offset, duration, title, cancellationToken);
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

    private static (TimeSpan End, double Duration, string Title) Validate(VodClipRequest r, TimeSpan streamLength)
    {
        var errors = new Dictionary<string, string[]>();
        var duration = r.Duration ?? 30;
        if (duration is < 5 or > 60)
        {
            errors["duration"] = ["Choose a length from 5 to 60 seconds"];
        }

        var title = (r.Title ?? string.Empty).Trim();
        if (title.Length == 0)
        {
            errors["title"] = ["Give the clip a title"];
        }
        else if (title.Length > MaxTitle)
        {
            errors["title"] = [$"Keep the title to {MaxTitle} characters"];
        }

        var end = TimeSpan.Zero;
        var m = EndPattern().Match((r.End ?? string.Empty).Trim());
        if (!m.Success)
        {
            errors["end"] = ["Use h:mm:ss, for example 1:23:45"];
        }
        else
        {
            var hours = m.Groups["h"].Success ? int.Parse(m.Groups["h"].Value, CultureInfo.InvariantCulture) : 0;
            end = new TimeSpan(hours, int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups["s"].Value, CultureInfo.InvariantCulture));
            if (end.TotalSeconds < duration && !errors.ContainsKey("duration"))
            {
                errors["end"] = [string.Create(CultureInfo.InvariantCulture, $"The clip ends {(int)end.TotalSeconds} seconds into the stream, so it cannot be {duration:0.#} seconds long")];
            }
            else if (end > streamLength)
            {
                errors["end"] = [$"The stream lasted {Length(streamLength)}, so the clip has to end before that"];
            }
        }

        return errors.Count > 0 ? throw new ValidationException(errors) : (end, duration, title);
    }

    /// <summary>"3h", "8h 55m", "45m", as the hub writes durations elsewhere.</summary>
    private static string Length(TimeSpan t)
    {
        var minutes = (int)Math.Round(t.TotalMinutes);
        var (h, min) = (minutes / 60, minutes % 60);
        return h == 0 ? $"{min}m" : min == 0 ? $"{h}h" : $"{h}h {min}m";
    }

    [GeneratedRegex(@"^(?:(?<h>\d{1,2}):)?(?<m>[0-5]?\d):(?<s>[0-5]\d)$")]
    private static partial Regex EndPattern();
}
