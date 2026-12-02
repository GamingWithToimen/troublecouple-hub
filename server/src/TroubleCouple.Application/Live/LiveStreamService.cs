using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Auth;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Live;

/// <summary>Turns Twitch's live events into streams, samples and stats (integrations.md §1.3–1.4, decision D10).</summary>
public sealed class LiveStreamService(IAppDbContext db, ITwitchApi twitch, IHubUsers users, LiveTracker tracker, ILiveNotifier notifier, Discord.DiscordNotificationService discord, TimeProvider clock)
{
    /// <summary>stream.online, or reconciliation finding the channel live.</summary>
    public async Task OnlineAsync(string twitchStreamId, DateTimeOffset startedAt, CancellationToken cancellationToken)
    {
        var known = await db.Streams.FirstOrDefaultAsync(s => s.TwitchStreamId == twitchStreamId, cancellationToken);
        if (known is not null)
        {
            // Redelivery or a restart in the middle of the stream: carry on with the same stream.
            if (known.Status == BroadcastStatuses.Live && tracker.Current?.StreamId != known.Id)
            {
                tracker.SetLive(await StateAsync(known, viewers: 0, cancellationToken));
            }

            if (known.Status == BroadcastStatuses.Live)
            {
                // A go-live alert lost between the two saves of the first delivery is queued now (once, deduped).
                await discord.QueueGoLiveAsync(known, null, cancellationToken);
            }

            return;
        }

        var live = await TryGetLiveAsync(cancellationToken);
        var from = startedAt.AddMinutes(-120);
        var to = startedAt.AddMinutes(60);
        var plans = await db.Streams.Where(s => s.Status == BroadcastStatuses.Scheduled && s.DeletedAt == null && s.StartsAt >= from && s.StartsAt <= to)
            .OrderBy(s => s.StartsAt).ToListAsync(cancellationToken);
        var stream = plans.FirstOrDefault(p => p.MatchesBroadcast(startedAt));
        if (stream is not null)
        {
            stream.GoLive(twitchStreamId, startedAt);
        }
        else
        {
            var categoryId = live?.CategoryId is { } c ? await ResolveCategoryAsync(c, live.CategoryName, cancellationToken) : null;
            var owner = (await users.ListAsync(cancellationToken)).FirstOrDefault(u => u.TeamRole == "owner") ?? (await users.ListAsync(cancellationToken)).First();
            stream = Broadcast.CreateUnplanned(twitchStreamId, live?.Title ?? "Live stream", categoryId, startedAt, owner.Id);
            db.Streams.Add(stream);
        }

        await Discord.DiscordSchedule.QueueAsync(db, clock.GetUtcNow(), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await discord.QueueGoLiveAsync(stream, live?.CategoryName, cancellationToken);
        tracker.SetLive(await StateAsync(stream, live?.ViewerCount ?? 0, cancellationToken));
        await notifier.LiveStatusChangedAsync(cancellationToken);
    }

    /// <summary>channel.update: title or game changed while live.</summary>
    public async Task ChannelUpdatedAsync(string? title, string? twitchCategoryId, string? categoryName, CancellationToken cancellationToken)
    {
        if (tracker.Current is not { } current || await db.Streams.FirstOrDefaultAsync(s => s.Id == current.StreamId, cancellationToken) is not { } stream)
        {
            return;
        }

        var categoryId = twitchCategoryId is { Length: > 0 } c ? await ResolveCategoryAsync(c, categoryName, cancellationToken) : null;
        stream.UpdateWhileLive(title, categoryId);
        await db.SaveChangesAsync(cancellationToken);
        tracker.Update(s => s with { Title = stream.Title, CategoryId = stream.CategoryId, CategoryName = categoryName ?? s.CategoryName });
        await notifier.LiveStatusChangedAsync(cancellationToken);
    }

    /// <summary>stream.offline (or reconciliation finding the channel offline): end the stream and compute its stats.</summary>
    public async Task OfflineAsync(CancellationToken cancellationToken)
    {
        var follows = tracker.Current?.FollowsThisStream ?? 0;
        var open = await db.Streams.Where(s => s.Status == BroadcastStatuses.Live).ToListAsync(cancellationToken);
        var now = clock.GetUtcNow();
        foreach (var stream in open)
        {
            stream.End(now);
            var samples = await db.ViewerSamples.Where(s => s.StreamId == stream.Id).ToListAsync(cancellationToken);
            var stats = await db.StreamStats.FirstOrDefaultAsync(s => s.StreamId == stream.Id, cancellationToken);
            var gained = stream.Id == tracker.Current?.StreamId ? follows : 0;
            if (stats is null)
            {
                db.StreamStats.Add(StreamStats.Compute(stream.Id, samples, gained, now));
            }
            else
            {
                stats.Recompute(samples, Math.Max(gained, stats.FollowersGained), now);
            }
        }

        if (open.Count > 0)
        {
            await Discord.DiscordSchedule.QueueAsync(db, now, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        tracker.SetOffline();
        if (open.Count > 0)
        {
            await notifier.LiveStatusChangedAsync(cancellationToken);
        }
    }

    /// <summary>After every (re)connect: EventSub does not replay missed messages (integrations.md §1.3).</summary>
    public async Task ReconcileAsync(CancellationToken cancellationToken)
    {
        TwitchLiveStream? live;
        try
        {
            live = await twitch.GetLiveStreamAsync(cancellationToken);
        }
        catch (Exception e) when (e is TwitchNotConnectedException or TwitchApiException)
        {
            return;
        }

        if (live is not null)
        {
            await OnlineAsync(live.StreamId, live.StartedAt, cancellationToken);
            tracker.Update(s => s with { Viewers = live.ViewerCount });
        }
        else
        {
            await OfflineAsync(cancellationToken);
        }
    }

    /// <summary>The poller's minute: one viewer sample, chat count for that minute, and the console update.</summary>
    public async Task RecordSampleAsync(CancellationToken cancellationToken)
    {
        if (tracker.Current is not { } current)
        {
            return;
        }

        var live = await twitch.GetLiveStreamAsync(cancellationToken);
        if (live is null || live.StreamId != current.TwitchStreamId)
        {
            await OfflineAsync(cancellationToken);
            if (live is not null)
            {
                await OnlineAsync(live.StreamId, live.StartedAt, cancellationToken);
            }

            return;
        }

        var chat = tracker.TakeChatCount();
        var categoryId = live.CategoryId is { } c ? await ResolveCategoryAsync(c, live.CategoryName, cancellationToken) : current.CategoryId;
        var sample = ViewerSample.Record(current.StreamId, clock.GetUtcNow(), live.ViewerCount, chat, categoryId);
        if (!await db.ViewerSamples.AnyAsync(s => s.StreamId == sample.StreamId && s.SampledAt == sample.SampledAt, cancellationToken))
        {
            db.ViewerSamples.Add(sample);
            await db.SaveChangesAsync(cancellationToken);
        }

        tracker.Update(s => s with { Viewers = live.ViewerCount, CategoryName = live.CategoryName ?? s.CategoryName });
        await notifier.LiveStatsAsync(tracker.Current ?? current, chat, cancellationToken);
    }

    private async Task<TwitchLiveStream?> TryGetLiveAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await twitch.GetLiveStreamAsync(cancellationToken);
        }
        catch (Exception e) when (e is TwitchNotConnectedException or TwitchApiException)
        {
            return null;
        }
    }

    private async Task<LiveState> StateAsync(Broadcast s, int viewers, CancellationToken cancellationToken)
    {
        var name = s.CategoryId is { } id ? await db.Categories.Where(c => c.Id == id).Select(c => c.Name).FirstOrDefaultAsync(cancellationToken) : null;
        return new LiveState(s.Id, s.TwitchStreamId!, s.ActualStartedAt ?? s.StartsAt, s.Title, s.CategoryId, name, viewers, 0);
    }

    /// <summary>The hub's category for a Twitch game id, created on first sight.</summary>
    private async Task<Guid?> ResolveCategoryAsync(string twitchCategoryId, string? name, CancellationToken cancellationToken)
    {
        var known = await db.Categories.FirstOrDefaultAsync(c => c.TwitchCategoryId == twitchCategoryId, cancellationToken);
        if (known is not null)
        {
            return known.Id;
        }

        TwitchCategory? found = null;
        try
        {
            found = await twitch.GetCategoryAsync(twitchCategoryId, cancellationToken);
        }
        catch (TwitchApiException)
        {
            // Fall back to the name from the event.
        }

        if (found is null && string.IsNullOrEmpty(name))
        {
            return null;
        }

        var category = Category.Create(twitchCategoryId, found?.Name ?? name!, found?.BoxArtUrl ?? string.Empty, clock.GetUtcNow());
        db.Categories.Add(category);
        await db.SaveChangesAsync(cancellationToken);
        return category.Id;
    }
}

/// <summary>Until SignalR is wired (Task 5) nothing is pushed.</summary>
public sealed class NullLiveNotifier : ILiveNotifier
{
    public Task LiveStatusChangedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task LiveStatsAsync(LiveState state, int chatPerMinute, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StreamSyncChangedAsync(Guid streamId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task ClipsChangedAsync(int added, string? title, string? creatorName, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task CommunityChangedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task SessionsChangedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task NotificationAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
