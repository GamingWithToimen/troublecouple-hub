using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Live;

namespace TroubleCouple.Api.Hubs;

/// <summary>Server → browser messages only (architecture.md §7); every write goes through REST. Same session cookie.</summary>
[Authorize]
public sealed class LiveHub : Hub;

/// <summary>The live console's numbers, as pushed each minute and returned by GET /api/live.</summary>
public sealed record LiveStatsDto(bool Live, Guid? StreamId, string? Title, string? CategoryName, DateTimeOffset? StartedAt, int Viewers, int ChatPerMinute, int FollowsThisStream)
{
    public static LiveStatsDto From(LiveState? s, int chatPerMinute) =>
        s is null ? new(false, null, null, null, null, 0, 0, 0) : new(true, s.StreamId, s.Title, s.CategoryName, s.StartedAt, s.Viewers, chatPerMinute, s.FollowsThisStream);
}

public sealed class SignalRLiveNotifier(IHubContext<LiveHub> hub) : ILiveNotifier
{
    public Task LiveStatusChangedAsync(CancellationToken cancellationToken) => hub.Clients.All.SendAsync("liveStatusChanged", cancellationToken);

    public Task LiveStatsAsync(LiveState state, int chatPerMinute, CancellationToken cancellationToken) =>
        hub.Clients.All.SendAsync("liveStats", LiveStatsDto.From(state, chatPerMinute), cancellationToken);

    public Task StreamSyncChangedAsync(Guid streamId, CancellationToken cancellationToken) =>
        hub.Clients.All.SendAsync("syncStatusChanged", new { streamId }, cancellationToken);

    public Task ClipsChangedAsync(int added, string? title, string? creatorName, CancellationToken cancellationToken) =>
        hub.Clients.All.SendAsync("clipsChanged", new { added, title, creatorName }, cancellationToken);

    public Task CommunityChangedAsync(CancellationToken cancellationToken) => hub.Clients.All.SendAsync("communityChanged", cancellationToken);

    public Task SessionsChangedAsync(CancellationToken cancellationToken) => hub.Clients.All.SendAsync("sessionsChanged", cancellationToken);

    public Task NotificationAsync(CancellationToken cancellationToken) => hub.Clients.All.SendAsync("notification", cancellationToken);
}
