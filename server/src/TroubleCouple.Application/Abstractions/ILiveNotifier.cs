using TroubleCouple.Application.Live;

namespace TroubleCouple.Application.Abstractions;

/// <summary>Pushes changes to open browsers (SignalR, architecture.md §7). The client refetches through REST.</summary>
public interface ILiveNotifier
{
    Task LiveStatusChangedAsync(CancellationToken cancellationToken);

    Task LiveStatsAsync(LiveState state, int chatPerMinute, CancellationToken cancellationToken);

    Task StreamSyncChangedAsync(Guid streamId, CancellationToken cancellationToken);

    /// <summary>New clips or highlights arrived; the creator is null for a highlight.</summary>
    Task ClipsChangedAsync(int added, string? title, string? creatorName, CancellationToken cancellationToken);

    /// <summary>Members, activity or the AutoMod queue changed; the Community page and the nav badge refetch.</summary>
    Task CommunityChangedAsync(CancellationToken cancellationToken);

    /// <summary>"sessionsChanged": a session, its players or its waitlist changed.</summary>
    Task SessionsChangedAsync(CancellationToken cancellationToken);

    /// <summary>"notification": the bell has something new.</summary>
    Task NotificationAsync(CancellationToken cancellationToken);
}
