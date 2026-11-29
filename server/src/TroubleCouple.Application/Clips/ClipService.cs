using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Common;
using TroubleCouple.Domain.Clips;
using TroubleCouple.Domain.Common;
using TroubleCouple.Domain.Outbox;

namespace TroubleCouple.Application.Clips;

public sealed record ClipDto(
    Guid Id, string Kind, string Title, string? Game, string CreatorName, DateTimeOffset CreatedAt, int DurationSec, int Views, int ViewsFirst24h,
    string Status, string ThumbnailUrl, string Url, Guid? StreamId);

/// <summary>Counts for the type segment, the game list and the header, over everything that is not archived.</summary>
public sealed record ClipFacetsDto(int All, int Clips, int Highlights, IReadOnlyList<string> Games, long TotalViews, int Uploads = 0);

public sealed record ClipPageDto(IReadOnlyList<ClipDto> Items, int Page, int TotalPages, int Total, int Matching, ClipFacetsDto Facets);

public sealed record ClipQuery(string? Q, string? Type, string? Game, string? Status, string? Sort, int Page = 1);

public sealed record ClipStatusRequest(string? Status);

public sealed record ToReviewDto(int Count);

/// <summary>The Content &amp; Clips page (api.md §7) and the hub review workflow (decision D6).</summary>
public sealed class ClipService(IAppDbContext db, ClipSyncService sync, Discord.DiscordNotificationService discord, TimeProvider clock)
{
    public const int PageSize = 24;
    public const string VideoDeleteType = "twitch.video.delete";
    private const string All = "all";
    private static readonly string[] Types = [All, ClipKinds.Clip, ClipKinds.Highlight, ClipKinds.Upload];
    private static readonly string[] Statuses = [All, .. ClipStatuses.All];
    private static readonly string[] Sorts = ["new", "views", "fast"];

    public async Task<ClipPageDto> ListAsync(ClipQuery query, CancellationToken cancellationToken)
    {
        var type = Check("type", query.Type, Types);
        var status = Check("status", query.Status, Statuses);
        var sort = Check("sort", query.Sort, Sorts);

        var visible = db.Clips.AsNoTracking().Where(c => c.HubStatus != ClipStatuses.Archived);
        var facets = new ClipFacetsDto(
            await visible.CountAsync(cancellationToken),
            await visible.CountAsync(c => c.Kind == ClipKinds.Clip, cancellationToken),
            await visible.CountAsync(c => c.Kind == ClipKinds.Highlight, cancellationToken),
            await visible.Where(c => c.GameName != null).Select(c => c.GameName!).Distinct().OrderBy(g => g).ToListAsync(cancellationToken),
            await visible.SumAsync(c => (long)c.ViewCount, cancellationToken),
            await visible.CountAsync(c => c.Kind == ClipKinds.Upload, cancellationToken));

        var clips = status == All ? visible : db.Clips.AsNoTracking().Where(c => c.HubStatus == status);
        if (type != All)
        {
            clips = clips.Where(c => c.Kind == type);
        }

        if (!string.IsNullOrWhiteSpace(query.Game) && query.Game != All)
        {
            clips = clips.Where(c => c.GameName == query.Game);
        }

        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var q = query.Q.Trim().ToLowerInvariant();
            clips = clips.Where(c => c.Title.ToLower().Contains(q) || c.CreatorName.ToLower().Contains(q) || (c.GameName != null && c.GameName.ToLower().Contains(q)));
        }

        clips = sort switch
        {
            "views" => clips.OrderByDescending(c => c.ViewCount).ThenByDescending(c => c.CreatedAtTwitch),
            "fast" => clips.OrderByDescending(c => c.ViewsFirst24h).ThenByDescending(c => c.CreatedAtTwitch),
            _ => clips.OrderByDescending(c => c.CreatedAtTwitch),
        };

        var matching = await clips.CountAsync(cancellationToken);
        var totalPages = Math.Max(1, (int)Math.Ceiling(matching / (double)PageSize));
        var page = Math.Clamp(query.Page, 1, totalPages);
        var items = await clips.Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(cancellationToken);
        return new ClipPageDto([.. items.Select(ToDto)], page, totalPages, facets.All, matching, facets);
    }

    public async Task<ClipDto> GetAsync(Guid id, CancellationToken cancellationToken) =>
        ToDto(await db.Clips.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, cancellationToken) ?? throw new NotFoundException("Clip not found"));

    public async Task<ToReviewDto> ToReviewAsync(CancellationToken cancellationToken) =>
        new(await db.Clips.CountAsync(c => c.HubStatus == ClipStatuses.Processing || c.HubStatus == ClipStatuses.Draft, cancellationToken));

    /// <summary>
    /// Decision D6: hub-only for clips. Archiving a highlight deletes it on Twitch after the 7-second Undo window;
    /// changing it back inside the window removes the waiting delete, so Twitch never hears about it.
    /// </summary>
    public async Task<ClipDto> SetStatusAsync(Guid id, ClipStatusRequest request, CancellationToken cancellationToken)
    {
        var clip = await db.Clips.SingleOrDefaultAsync(c => c.Id == id, cancellationToken) ?? throw new NotFoundException("Clip not found");
        var before = clip.HubStatus;
        try
        {
            clip.SetStatus(request.Status ?? string.Empty);
        }
        catch (DomainValidationException e)
        {
            throw new ValidationException(new Dictionary<string, string[]> { [e.Field] = [e.Message] });
        }

        if (clip.Kind == ClipKinds.Highlight && clip.VideoId is { } videoId)
        {
            if (clip.HubStatus == ClipStatuses.Archived && before != ClipStatuses.Archived)
            {
                db.OutboxMessages.Add(OutboxMessage.Create(VideoDeleteType, "clip", clip.Id, JsonSerializer.Serialize(new VideoDeletePayload(videoId)), clock.GetUtcNow(), Streams.TwitchSchedule.UndoWindow));
            }
            else if (clip.HubStatus != ClipStatuses.Archived && before == ClipStatuses.Archived)
            {
                var waiting = await db.OutboxMessages
                    .Where(m => m.Type == VideoDeleteType && m.AggregateId == clip.Id && m.Status == OutboxStatuses.Pending)
                    .ToListAsync(cancellationToken);
                db.OutboxMessages.RemoveRange(waiting);
            }
        }

        if (clip.HubStatus == ClipStatuses.Published && before != ClipStatuses.Published)
        {
            await discord.QueueClipFeedAsync(clip, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        return ToDto(clip);
    }

    /// <summary>"Sync from Twitch" now.</summary>
    public Task<ClipSyncResult> SyncAsync(CancellationToken cancellationToken) => TwitchAsync(sync.SyncAllAsync, cancellationToken);

    /// <summary>"Import all from Twitch": every existing clip of the channel, plus the highlights.</summary>
    public Task<ClipSyncResult> ImportAsync(CancellationToken cancellationToken) =>
        TwitchAsync(
            async ct =>
            {
                var clips = await sync.ImportChannelAsync(ct);
                var highlights = await sync.SyncHighlightsAsync(ct);
                return new ClipSyncResult(clips.Added + highlights.Added, clips.Updated + highlights.Updated);
            },
            cancellationToken);

    private static async Task<ClipSyncResult> TwitchAsync(Func<CancellationToken, Task<ClipSyncResult>> work, CancellationToken cancellationToken)
    {
        try
        {
            return await work(cancellationToken);
        }
        catch (TwitchNotConnectedException)
        {
            throw new ConflictException("Twitch is not connected. Reconnect it in Settings to sync clips.");
        }
        catch (TwitchApiException)
        {
            throw new ConflictException("Twitch did not answer. Try again in a moment.");
        }
        catch (DbUpdateException)
        {
            // Most likely the background sync saved the same new clip a moment earlier.
            throw new ConflictException("The clips could not be saved. Try again in a moment.");
        }
    }

    private static string Check(string field, string? value, string[] allowed)
    {
        var v = string.IsNullOrWhiteSpace(value) ? allowed[0] : value.Trim().ToLowerInvariant();
        return allowed.Contains(v)
            ? v
            : throw new ValidationException(new Dictionary<string, string[]> { [field] = [$"Use one of: {string.Join(", ", allowed)}"] });
    }

    internal static ClipDto ToDto(Clip c) =>
        new(c.Id, c.Kind, c.Title, c.GameName, c.CreatorName, c.CreatedAtTwitch, c.DurationSec, c.ViewCount, c.ViewsFirst24h, c.HubStatus, c.ThumbnailUrl, c.Url, c.StreamId);

    internal sealed record VideoDeletePayload(string VideoId);
}

/// <summary>Deletes an archived highlight on Twitch once the Undo window has passed (decision D6).</summary>
public sealed class TwitchVideoDeleteHandler(IAppDbContext db, ITwitchApi twitch) : IOutboxHandler
{
    public string Type => ClipService.VideoDeleteType;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        // An Undo that arrived after the outbox claimed this message: the highlight is no longer archived, so it stays.
        var stillArchived = await db.Clips.AnyAsync(c => c.Id == message.AggregateId && c.HubStatus == ClipStatuses.Archived, cancellationToken);
        if (!stillArchived)
        {
            return;
        }

        var payload = JsonSerializer.Deserialize<ClipService.VideoDeletePayload>(message.Payload)!;
        try
        {
            await twitch.DeleteVideosAsync([payload.VideoId], cancellationToken);
        }
        catch (TwitchApiException e) when (e.Status == 404)
        {
            // Already gone on Twitch.
        }
    }
}
