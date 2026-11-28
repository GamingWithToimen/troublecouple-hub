using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Outbox;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Streams;

/// <summary>Outbox messages that keep the Twitch schedule in step with the hub (integrations.md §1.5).</summary>
public static class TwitchSchedule
{
    public const string UpsertType = "twitch.schedule.upsert";
    public const string CancelType = "twitch.schedule.cancel";
    public const string DeleteType = "twitch.schedule.delete";
    public const string Aggregate = "stream";

    /// <summary>Decision D16: the Twitch delete waits until the Undo toast is gone.</summary>
    public static readonly TimeSpan UndoWindow = TimeSpan.FromSeconds(7);

    public static OutboxMessage Upsert(Guid streamId, DateTimeOffset now) => OutboxMessage.Create(UpsertType, Aggregate, streamId, "{}", now);

    public static OutboxMessage Cancel(Guid streamId, DateTimeOffset now) => OutboxMessage.Create(CancelType, Aggregate, streamId, "{}", now);

    /// <param name="segmentId">Null when the create has not reached Twitch yet; the handler then uses the id it got meanwhile.</param>
    public static OutboxMessage Delete(Guid streamId, string? segmentId, DateTimeOffset now) =>
        OutboxMessage.Create(DeleteType, Aggregate, streamId, JsonSerializer.Serialize(new DeletePayload(segmentId)), now, UndoWindow);

    internal sealed record DeletePayload(string? SegmentId);
}

/// <summary>Shared by the schedule handlers: load the stream and record the result on it.</summary>
public abstract class TwitchScheduleHandlerBase(IAppDbContext db) : IOutboxHandler
{
    public abstract string Type { get; }

    protected IAppDbContext Db => db;

    public abstract Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken);

    public async Task OnFailedAsync(OutboxMessage message, string error, CancellationToken cancellationToken)
    {
        if (await LoadAsync(message, cancellationToken) is { } stream)
        {
            stream.MarkSyncFailed(error);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    protected Task<Broadcast?> LoadAsync(OutboxMessage message, CancellationToken cancellationToken) =>
        db.Streams.SingleOrDefaultAsync(s => s.Id == message.AggregateId, cancellationToken);

    /// <summary>Only "synced" when no newer change for this stream is still on its way.</summary>
    protected async Task MarkSyncedAsync(Broadcast stream, OutboxMessage message, CancellationToken cancellationToken)
    {
        var newer = await db.OutboxMessages.AnyAsync(
            m => m.AggregateId == stream.Id && m.Id != message.Id && (m.Status == OutboxStatuses.Pending || m.Status == OutboxStatuses.Processing),
            cancellationToken);
        if (!newer)
        {
            stream.MarkSynced();
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Creates or updates the segment with the stream's current data, so the order of messages never matters.</summary>
public sealed class TwitchScheduleUpsertHandler(IAppDbContext db, ITwitchApi twitch) : TwitchScheduleHandlerBase(db)
{
    public override string Type => TwitchSchedule.UpsertType;

    public override async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var stream = await LoadAsync(message, cancellationToken);
        if (stream is null || stream.DeletedAt is not null || stream.Status != BroadcastStatuses.Scheduled)
        {
            return; // Deleted, cancelled or back to draft since: a later message handles it.
        }

        var categoryId = await Db.Categories.Where(c => c.Id == stream.CategoryId).Select(c => c.TwitchCategoryId).SingleOrDefaultAsync(cancellationToken);
        var segment = new TwitchSegment(stream.StartsAt, stream.DurationMin, stream.Title, categoryId);
        if (stream.TwitchSegmentId is { } existing)
        {
            try
            {
                await twitch.UpdateSegmentAsync(existing, segment, cancellationToken);
            }
            catch (TwitchApiException e) when (e.Status == (int)HttpStatusCode.NotFound)
            {
                // Removed on Twitch by hand: put it back.
                stream.SetSegment(await twitch.CreateSegmentAsync(segment, cancellationToken));
            }
        }
        else
        {
            stream.SetSegment(await twitch.CreateSegmentAsync(segment, cancellationToken));
        }

        await MarkSyncedAsync(stream, message, cancellationToken);
    }
}

public sealed class TwitchScheduleCancelHandler(IAppDbContext db, ITwitchApi twitch) : TwitchScheduleHandlerBase(db)
{
    public override string Type => TwitchSchedule.CancelType;

    public override async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var stream = await LoadAsync(message, cancellationToken);
        if (stream?.TwitchSegmentId is null || stream.Status != BroadcastStatuses.Cancelled)
        {
            return;
        }

        await twitch.CancelSegmentAsync(stream.TwitchSegmentId, cancellationToken);
        await MarkSyncedAsync(stream, message, cancellationToken);
    }
}

public sealed class TwitchScheduleDeleteHandler(IAppDbContext db, ITwitchApi twitch) : TwitchScheduleHandlerBase(db)
{
    public override string Type => TwitchSchedule.DeleteType;

    public override async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var stream = await LoadAsync(message, cancellationToken);
        if (stream is { DeletedAt: null })
        {
            return; // Restored within the Undo window.
        }

        var payload = JsonSerializer.Deserialize<TwitchSchedule.DeletePayload>(message.Payload)!;
        if ((stream?.TwitchSegmentId ?? payload.SegmentId) is not { } segmentId)
        {
            return; // Never reached Twitch.
        }

        try
        {
            await twitch.DeleteSegmentAsync(segmentId, cancellationToken);
        }
        catch (TwitchApiException e) when (e.Status == (int)HttpStatusCode.NotFound)
        {
            // Already gone on Twitch.
        }

        if (stream is not null)
        {
            stream.SetSegment(null);
            await Db.SaveChangesAsync(cancellationToken);
        }
    }
}
