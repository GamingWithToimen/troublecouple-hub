using TroubleCouple.Application.Live;

namespace TroubleCouple.Application.Abstractions;

/// <summary>Pushes changes to open browsers (SignalR, architecture.md §7). The client refetches through REST.</summary>
public interface ILiveNotifier
{
    Task LiveStatusChangedAsync(CancellationToken cancellationToken);

    Task LiveStatsAsync(LiveState state, int chatPerMinute, CancellationToken cancellationToken);

    Task StreamSyncChangedAsync(Guid streamId, CancellationToken cancellationToken);
}
