using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Common;
using TroubleCouple.Domain.Common;
using TroubleCouple.Domain.Outbox;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Streams;

public sealed record StreamDto(
    Guid Id, string Title, CategoryDto? Category, DateTimeOffset StartsAt, string Date, string Time, int DurationMin, string Status,
    string Description, IReadOnlyList<string> Tags, bool PostDiscordAlert, string? CancelReason, string SyncStatus, string? SyncError,
    StreamStatsDto? Stats, string Etag, string? TwitchStreamId);

public sealed record StreamStatsDto(decimal AvgViewers, int PeakViewers, int FollowersGained, int ChatMessages);

/// <summary>The stream form. Date and time are in workspace time (Europe/Amsterdam), not UTC.</summary>
public sealed record StreamRequest(
    string? Title, Guid? CategoryId, string? Date, string? Time, int DurationMin, string? Status, string? Description,
    IReadOnlyList<string>? Tags, bool PostDiscordAlert);

public sealed record CancelRequest(string? Reason);

/// <summary>Calendar range: streams and the gaming sessions in it (api.md §6).</summary>
public sealed record CalendarDto(IReadOnlyList<StreamDto> Streams, IReadOnlyList<Sessions.SessionCalendarDto> Sessions);

public sealed record PastPageDto(IReadOnlyList<StreamDto> Items, int Page, int TotalPages);

/// <summary>Stream Management use cases (api.md §6). Every Twitch write is an outbox row in the same SaveChanges (ADR-003).</summary>
public sealed class StreamService(IAppDbContext db, TimeProvider clock)
{
    public const string Changed = "This stream changed in another tab. Reload to see the latest version";
    private const int PastPageSize = 20;

    public async Task<CalendarDto> GetRangeAsync(string? from, string? to, CancellationToken cancellationToken)
    {
        var zone = await TimeZoneAsync(cancellationToken);
        var start = WorkspaceTime.ToUtc(ParseDate(from, "from"), TimeOnly.MinValue, zone);
        var end = WorkspaceTime.ToUtc(ParseDate(to, "to"), TimeOnly.MinValue, zone);
        var streams = await Query().Where(s => s.StartsAt >= start && s.StartsAt < end).OrderBy(s => s.StartsAt).ToListAsync(cancellationToken);
        var sessions = await db.GamingSessions.AsNoTracking()
            .Where(s => s.Status != TroubleCouple.Domain.Sessions.SessionStatuses.Cancelled && s.StartsAt >= start && s.StartsAt < end)
            .OrderBy(s => s.StartsAt)
            .Join(db.Categories, s => s.CategoryId, c => c.Id, (s, c) => new Sessions.SessionCalendarDto(s.Id, s.Title, c.Name, s.StartsAt))
            .ToListAsync(cancellationToken);
        return new CalendarDto(await ToDtosAsync(streams, zone, cancellationToken), sessions);
    }

    public async Task<IReadOnlyList<StreamDto>> GetUpcomingAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var streams = await Query()
            .Where(s => (s.Status == BroadcastStatuses.Draft || s.Status == BroadcastStatuses.Scheduled) && s.StartsAt > now)
            .OrderBy(s => s.StartsAt)
            .ToListAsync(cancellationToken);
        return await ToDtosAsync(streams, await TimeZoneAsync(cancellationToken), cancellationToken);
    }

    public async Task<PastPageDto> GetPastAsync(int page, CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        var now = clock.GetUtcNow();
        var past = Query().Where(s => s.Status == BroadcastStatuses.Ended || (s.Status != BroadcastStatuses.Live && s.StartsAt <= now));
        var total = await past.CountAsync(cancellationToken);
        var streams = await past.OrderByDescending(s => s.StartsAt).Skip((page - 1) * PastPageSize).Take(PastPageSize).ToListAsync(cancellationToken);
        return new PastPageDto(await ToDtosAsync(streams, await TimeZoneAsync(cancellationToken), cancellationToken), page, Math.Max(1, (int)Math.Ceiling(total / (double)PastPageSize)));
    }

    public async Task<StreamDto> GetAsync(Guid id, CancellationToken cancellationToken) => await ToDtoAsync(await LoadAsync(id, cancellationToken), cancellationToken);

    public async Task<StreamDto> CreateAsync(StreamRequest request, Guid userId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var details = await DetailsAsync(request, cancellationToken);
        var stream = Domain(() => Broadcast.Create(details, request.Status ?? BroadcastStatuses.Scheduled, userId, now));
        db.Streams.Add(stream);
        await MarkCategoryUsedAsync(details.CategoryId, now, cancellationToken);
        await QueueUpsertAsync(stream, now, cancellationToken);
        await SaveAsync(cancellationToken);
        return await ToDtoAsync(stream, cancellationToken);
    }

    public async Task<StreamDto> UpdateAsync(Guid id, StreamRequest request, string? ifMatch, CancellationToken cancellationToken)
    {
        var stream = await LoadAsync(id, cancellationToken);
        CheckEtag(stream, ifMatch);
        if (stream.Status == BroadcastStatuses.Ended)
        {
            return await CorrectPastAsync(stream, request, cancellationToken);
        }

        var now = clock.GetUtcNow();
        var details = await DetailsAsync(request, cancellationToken);
        Domain(() => stream.Update(details, now));
        await MarkCategoryUsedAsync(details.CategoryId, now, cancellationToken);
        await QueueUpsertAsync(stream, now, cancellationToken);
        await SaveAsync(cancellationToken);
        return await ToDtoAsync(stream, cancellationToken);
    }

    /// <summary>A stream that already happened: game, title and notes can be fixed; its times came from Twitch.</summary>
    private async Task<StreamDto> CorrectPastAsync(Broadcast stream, StreamRequest request, CancellationToken cancellationToken)
    {
        if (request.CategoryId is { } c && !await db.Categories.AnyAsync(x => x.Id == c, cancellationToken))
        {
            throw new ValidationException(new Dictionary<string, string[]> { ["categoryId"] = ["Choose a category"] });
        }

        Domain(() => stream.CorrectRecord(request.Title, request.CategoryId, request.Description, request.Tags ?? []));
        await SaveAsync(cancellationToken);
        return await ToDtoAsync(stream, cancellationToken);
    }

    public async Task<StreamDto> PublishAsync(Guid id, CancellationToken cancellationToken)
    {
        var stream = await LoadAsync(id, cancellationToken);
        var now = clock.GetUtcNow();
        Domain(() => stream.Publish(now));
        await QueueUpsertAsync(stream, now, cancellationToken);
        await SaveAsync(cancellationToken);
        return await ToDtoAsync(stream, cancellationToken);
    }

    public async Task<StreamDto> CancelAsync(Guid id, CancelRequest request, CancellationToken cancellationToken)
    {
        var stream = await LoadAsync(id, cancellationToken);
        var now = clock.GetUtcNow();
        if (request.Reason?.Trim().Length > 200)
        {
            throw new ValidationException(new Dictionary<string, string[]> { ["reason"] = ["Keep the reason to 200 characters"] });
        }

        Domain(() => stream.Cancel(request.Reason, now));
        if (stream.TwitchSegmentId is not null)
        {
            db.OutboxMessages.Add(TwitchSchedule.Cancel(stream.Id, now));
        }

        await SaveAsync(cancellationToken);
        return await ToDtoAsync(stream, cancellationToken);
    }

    /// <summary>Gone from the hub at once; the Twitch segment goes after the Undo window (D16).</summary>
    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var stream = await LoadAsync(id, cancellationToken);
        var now = clock.GetUtcNow();
        var onTwitch = stream.TwitchSegmentId is not null || await PendingAsync(stream.Id, TwitchSchedule.UpsertType).AnyAsync(cancellationToken);
        Domain(() => stream.Delete(now));
        if (onTwitch)
        {
            db.OutboxMessages.Add(TwitchSchedule.Delete(stream.Id, stream.TwitchSegmentId, now));
        }

        await SaveAsync(cancellationToken);
    }

    public async Task<StreamDto> RestoreAsync(Guid id, CancellationToken cancellationToken)
    {
        var stream = await db.Streams.SingleOrDefaultAsync(s => s.Id == id, cancellationToken) ?? throw new NotFoundException("Stream not found");
        var now = clock.GetUtcNow();
        Domain(() => stream.Restore(now));
        var waiting = await PendingAsync(stream.Id, TwitchSchedule.DeleteType).ToListAsync(cancellationToken);
        if (waiting.Count > 0)
        {
            db.OutboxMessages.RemoveRange(waiting); // still inside the Undo window: Twitch never hears about it
        }
        else
        {
            await QueueUpsertAsync(stream, now, cancellationToken); // the segment was removed: create it again
        }

        await SaveAsync(cancellationToken);
        return await ToDtoAsync(stream, cancellationToken);
    }

    /// <summary>"Retry" on a failed sync: send the stream's current state again.</summary>
    public async Task<StreamDto> RetrySyncAsync(Guid id, CancellationToken cancellationToken)
    {
        var stream = await LoadAsync(id, cancellationToken);
        var now = clock.GetUtcNow();
        var failed = await db.OutboxMessages.Where(m => m.AggregateId == stream.Id && m.Status == OutboxStatuses.Failed).ToListAsync(cancellationToken);
        if (failed.Count > 0)
        {
            failed.ForEach(m => m.RetryNow(now));
        }
        else if (stream.Status == BroadcastStatuses.Cancelled && stream.TwitchSegmentId is not null)
        {
            db.OutboxMessages.Add(TwitchSchedule.Cancel(stream.Id, now));
        }
        else
        {
            await QueueUpsertAsync(stream, now, cancellationToken);
        }

        if (stream.NeedsTwitch)
        {
            stream.MarkSyncPending();
        }

        await SaveAsync(cancellationToken);
        return await ToDtoAsync(stream, cancellationToken);
    }

    private IQueryable<Broadcast> Query() => db.Streams.Where(s => s.DeletedAt == null);

    private async Task<Broadcast> LoadAsync(Guid id, CancellationToken cancellationToken) =>
        await Query().SingleOrDefaultAsync(s => s.Id == id, cancellationToken) ?? throw new NotFoundException("Stream not found");

    private IQueryable<OutboxMessage> PendingAsync(Guid streamId, string type) =>
        db.OutboxMessages.Where(m => m.AggregateId == streamId && m.Type == type && m.Status == OutboxStatuses.Pending);

    /// <summary>One pending upsert per stream is enough: the handler always sends the latest data.</summary>
    private async Task QueueUpsertAsync(Broadcast stream, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (stream.Status == BroadcastStatuses.Scheduled && !await PendingAsync(stream.Id, TwitchSchedule.UpsertType).AnyAsync(cancellationToken))
        {
            db.OutboxMessages.Add(TwitchSchedule.Upsert(stream.Id, now));
        }
    }

    private async Task MarkCategoryUsedAsync(Guid categoryId, DateTimeOffset now, CancellationToken cancellationToken) =>
        (await db.Categories.SingleAsync(c => c.Id == categoryId, cancellationToken)).MarkUsed(now);

    private async Task<BroadcastDetails> DetailsAsync(StreamRequest r, CancellationToken cancellationToken)
    {
        var errors = new FieldErrors();
        var dateOk = DateOnly.TryParseExact(r.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date);
        var timeOk = TimeOnly.TryParseExact(r.Time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time);
        var categoryOk = r.CategoryId is { } c && await db.Categories.AnyAsync(x => x.Id == c, cancellationToken);
        errors.Check(dateOk, "date", "Pick a date")
            .Check(timeOk, "time", "Pick a start time")
            .Check(categoryOk, "categoryId", "Choose a category")
            .ThrowIfAny();

        var startsAt = WorkspaceTime.ToUtc(date, time, await TimeZoneAsync(cancellationToken));
        return new BroadcastDetails(r.Title ?? string.Empty, r.CategoryId!.Value, startsAt, r.DurationMin, r.Description, r.Tags ?? [], r.PostDiscordAlert);
    }

    private static void CheckEtag(Broadcast stream, string? ifMatch)
    {
        if (ifMatch is null || ifMatch.Trim('"', ' ', 'W', '/') != stream.Revision.ToString(CultureInfo.InvariantCulture))
        {
            throw new PreconditionFailedException(Changed);
        }
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        // Whatever changes the Twitch schedule also refreshes the #stream-schedule post on Discord.
        if (db.OutboxMessages.Local.Any(m => m.Type.StartsWith("twitch.schedule.", StringComparison.Ordinal)))
        {
            await Discord.DiscordSchedule.QueueAsync(db, clock.GetUtcNow(), cancellationToken);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new PreconditionFailedException(Changed);
        }
    }

    /// <summary>Domain rules become field errors (400) or state conflicts (409).</summary>
    private static T Domain<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (DomainValidationException e)
        {
            throw new ValidationException(new Dictionary<string, string[]> { [e.Field] = [e.Message] });
        }
        catch (InvalidOperationException e)
        {
            throw new ConflictException(e.Message);
        }
    }

    private static void Domain(Action action) => Domain(() =>
    {
        action();
        return true;
    });

    private static DateOnly ParseDate(string? value, string field) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d
            : throw new ValidationException(new Dictionary<string, string[]> { [field] = ["Use a date like 2026-12-01"] });

    private Task<string> TimeZoneAsync(CancellationToken cancellationToken) => db.Workspaces.Select(w => w.TimeZone).FirstAsync(cancellationToken);

    private async Task<StreamDto> ToDtoAsync(Broadcast stream, CancellationToken cancellationToken) =>
        (await ToDtosAsync([stream], await TimeZoneAsync(cancellationToken), cancellationToken))[0];

    private async Task<IReadOnlyList<StreamDto>> ToDtosAsync(IReadOnlyList<Broadcast> streams, string zone, CancellationToken cancellationToken)
    {
        var ids = streams.Where(s => s.CategoryId != null).Select(s => s.CategoryId!.Value).Distinct().ToList();
        var categories = await db.Categories.AsNoTracking().Where(c => ids.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => new CategoryDto(c.Id, c.TwitchCategoryId, c.Name, c.BoxArtUrl), cancellationToken);
        var streamIds = streams.Select(s => s.Id).ToList();
        var stats = await db.StreamStats.AsNoTracking().Where(st => streamIds.Contains(st.StreamId))
            .ToDictionaryAsync(st => st.StreamId, st => new StreamStatsDto(st.AvgViewers, st.PeakViewers, st.FollowersGained, st.ChatMessages), cancellationToken);
        return [.. streams.Select(s =>
        {
            var (date, time) = WorkspaceTime.ToLocal(s.StartsAt, zone);
            return new StreamDto(
                s.Id, s.Title, s.CategoryId is { } c ? categories[c] : null, s.StartsAt, date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                time.ToString("HH:mm", CultureInfo.InvariantCulture), s.DurationMin, s.Status, s.Description, s.Tags, s.PostDiscordAlert,
                s.CancelReason, s.SyncStatus, s.SyncError, stats.GetValueOrDefault(s.Id), s.Revision.ToString(CultureInfo.InvariantCulture), s.TwitchStreamId);
        })];
    }
}
