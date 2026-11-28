namespace TroubleCouple.Application.Live;

/// <summary>What the console shows while live. Kept in memory; the database has the stream and its samples.</summary>
public sealed record LiveState(Guid StreamId, string TwitchStreamId, DateTimeOffset StartedAt, string Title, Guid? CategoryId, string? CategoryName, int Viewers, int FollowsThisStream);

/// <summary>
/// Live state and counters shared by EventSub, the poller and SignalR (one process, architecture.md §1).
/// After a restart it is rebuilt by reconciliation; counts between the restart and the next sample are lost.
/// </summary>
public sealed class LiveTracker
{
    private static readonly TimeSpan RememberMessages = TimeSpan.FromMinutes(10);
    private readonly Lock _lock = new();
    private readonly Dictionary<string, DateTimeOffset> _seen = [];
    private LiveState? _current;
    private int _chat;

    public LiveState? Current
    {
        get
        {
            lock (_lock)
            {
                return _current;
            }
        }
    }

    public void SetLive(LiveState state)
    {
        lock (_lock)
        {
            _current = state;
        }
    }

    public void SetOffline()
    {
        lock (_lock)
        {
            _current = null;
            _chat = 0;
            LastChatPerMinute = 0;
        }
    }

    public void Update(Func<LiveState, LiveState> change)
    {
        lock (_lock)
        {
            if (_current is not null)
            {
                _current = change(_current);
            }
        }
    }

    public void AddFollow() => Update(s => s with { FollowsThisStream = s.FollowsThisStream + 1 });

    public void AddChatMessage()
    {
        lock (_lock)
        {
            if (_current is not null)
            {
                _chat++;
            }
        }
    }

    /// <summary>Messages since the last sample; the counter starts again at zero.</summary>
    public int TakeChatCount()
    {
        lock (_lock)
        {
            var count = _chat;
            _chat = 0;
            LastChatPerMinute = count;
            return count;
        }
    }

    /// <summary>Chat messages in the last sampled minute (the console's "Chat / min").</summary>
    public int LastChatPerMinute { get; private set; }

    /// <summary>EventSub may deliver a message twice; returns false for a message id seen in the last 10 minutes.</summary>
    public bool FirstTime(string messageId, DateTimeOffset now)
    {
        lock (_lock)
        {
            foreach (var old in _seen.Where(p => now - p.Value > RememberMessages).Select(p => p.Key).ToList())
            {
                _seen.Remove(old);
            }

            return _seen.TryAdd(messageId, now);
        }
    }
}
