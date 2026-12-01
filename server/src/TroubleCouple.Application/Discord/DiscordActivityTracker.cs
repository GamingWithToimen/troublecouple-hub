using System.Collections.Concurrent;
using TroubleCouple.Application.Abstractions;

namespace TroubleCouple.Application.Discord;

/// <summary>A message for "Recent messages": in memory only, never stored (D17).</summary>
public sealed record RecentMessage(string Author, bool Bot, string ChannelId, string Text, DateTimeOffset At);

/// <summary>Counts since the last flush, per workspace-local day.</summary>
public sealed record DiscordCounters(
    IReadOnlyDictionary<DateOnly, IReadOnlyDictionary<string, int>> MessagesPerChannel,
    IReadOnlyDictionary<DateOnly, int> Joins,
    IReadOnlyDictionary<DateOnly, int> Leaves,
    IReadOnlyDictionary<DateOnly, int> AutomodBlocks)
{
    public bool IsEmpty => MessagesPerChannel.Count == 0 && Joins.Count == 0 && Leaves.Count == 0 && AutomodBlocks.Count == 0;
}

/// <summary>What TC Bot has seen since the last flush (singleton). The jobs write the counts to the daily tables every minute.</summary>
public sealed class DiscordActivityTracker
{
    public const int RecentCount = 5;
    public const int RaidJoins = 30;
    private static readonly TimeSpan RaidWindow = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan RaidLock = TimeSpan.FromMinutes(10);

    private readonly Lock _gate = new();
    private readonly LinkedList<RecentMessage> _recent = new();
    private readonly Queue<DateTimeOffset> _joins = new();
    private readonly ConcurrentDictionary<string, int> _voice = new();
    private Dictionary<(DateOnly Day, string Channel), int> _messages = [];
    private Dictionary<DateOnly, int> _joinCounts = [];
    private Dictionary<DateOnly, int> _leaveCounts = [];
    private Dictionary<DateOnly, int> _blocks = [];
    private DateTimeOffset? _lockedAt;

    public IReadOnlyList<RecentMessage> Recent
    {
        get
        {
            lock (_gate)
            {
                return [.. _recent];
            }
        }
    }

    public IReadOnlyDictionary<string, int> VoiceCounts => _voice;

    public void Record(DiscordGatewayEvent e, DateOnly day)
    {
        lock (_gate)
        {
            switch (e)
            {
                case MessageSeen m:
                    // A message sent before the last recount's cutoff is already in Discord's history count.
                    if (m.At >= _recountedUntil)
                    {
                        _messages[(day, m.ChannelId)] = _messages.GetValueOrDefault((day, m.ChannelId)) + 1;
                    }

                    _recent.AddFirst(new RecentMessage(m.AuthorName, m.IsBot, m.ChannelId, string.IsNullOrWhiteSpace(m.Content) ? "posted an image" : m.Content, m.At));
                    while (_recent.Count > RecentCount)
                    {
                        _recent.RemoveLast();
                    }

                    break;
                case MemberJoined j:
                    _joinCounts[day] = _joinCounts.GetValueOrDefault(day) + 1;
                    _joins.Enqueue(j.At);
                    break;
                case MemberLeft:
                    _leaveCounts[day] = _leaveCounts.GetValueOrDefault(day) + 1;
                    break;
                case AutoModBlocked:
                    _blocks[day] = _blocks.GetValueOrDefault(day) + 1;
                    break;
                case VoiceCountChanged v:
                    _voice[v.ChannelId] = v.Count;
                    break;
            }
        }
    }

    /// <summary>A message that was deleted again (caps filter) leaves "Recent messages".</summary>
    public void Forget(DateTimeOffset at, string channelId)
    {
        lock (_gate)
        {
            var node = _recent.First;
            while (node is not null && !(node.Value.At == at && node.Value.ChannelId == channelId))
            {
                node = node.Next;
            }

            if (node is not null)
            {
                _recent.Remove(node);
            }
        }
    }

    public DiscordCounters TakeCounters()
    {
        lock (_gate)
        {
            var messages = _messages.GroupBy(kv => kv.Key.Day).ToDictionary(
                g => g.Key, g => (IReadOnlyDictionary<string, int>)g.ToDictionary(kv => kv.Key.Channel, kv => kv.Value));
            var counters = new DiscordCounters(messages, _joinCounts, _leaveCounts, _blocks);
            _messages = [];
            _joinCounts = [];
            _leaveCounts = [];
            _blocks = [];
            return counters;
        }
    }

    /// <summary>Takes the not yet saved message counts of these days (a history recount replaces them).</summary>
    public IReadOnlyDictionary<(DateOnly Day, string Channel), int> TakeMessages(DateOnly from, DateOnly to, DateTimeOffset cutoff)
    {
        lock (_gate)
        {
            var taken = _messages.Where(kv => kv.Key.Day >= from && kv.Key.Day <= to).ToDictionary(kv => kv.Key, kv => kv.Value);
            foreach (var key in taken.Keys)
            {
                _messages.Remove(key);
            }

            _previousRecountedUntil = _recountedUntil;
            if (cutoff > _recountedUntil)
            {
                _recountedUntil = cutoff;
            }

            return taken;
        }
    }

    /// <summary>A recount that failed gives its taken counts back and forgets its cutoff, so nothing is lost.</summary>
    public void RestoreMessages(IReadOnlyDictionary<(DateOnly Day, string Channel), int> taken)
    {
        lock (_gate)
        {
            foreach (var (key, n) in taken)
            {
                _messages[key] = _messages.GetValueOrDefault(key) + n;
            }

            _recountedUntil = _previousRecountedUntil;
        }
    }

    private DateTimeOffset _recountedUntil = DateTimeOffset.MinValue;
    private DateTimeOffset _previousRecountedUntil = DateTimeOffset.MinValue;

    /// <summary>Puts counts back when a flush failed, so nothing is lost.</summary>
    public void Restore(DiscordCounters counters)
    {
        lock (_gate)
        {
            foreach (var (day, channels) in counters.MessagesPerChannel)
            {
                foreach (var (channel, n) in channels)
                {
                    _messages[(day, channel)] = _messages.GetValueOrDefault((day, channel)) + n;
                }
            }

            Add(_joinCounts, counters.Joins);
            Add(_leaveCounts, counters.Leaves);
            Add(_blocks, counters.AutomodBlocks);
        }

        static void Add(Dictionary<DateOnly, int> into, IReadOnlyDictionary<DateOnly, int> from)
        {
            foreach (var (day, n) in from)
            {
                into[day] = into.GetValueOrDefault(day) + n;
            }
        }
    }

    /// <summary>More than 30 joins within a minute (raid protection).</summary>
    public bool IsRaid(DateTimeOffset now)
    {
        lock (_gate)
        {
            while (_joins.Count > 0 && now - _joins.Peek() > RaidWindow)
            {
                _joins.Dequeue();
            }

            return _joins.Count > RaidJoins;
        }
    }

    /// <summary>While joins are locked for a raid.</summary>
    public bool RaidLockActive(DateTimeOffset now)
    {
        lock (_gate)
        {
            return _lockedAt is { } at && now - at < RaidLock;
        }
    }

    /// <summary>Set by the refresh when Discord offers no role member counts; the member cache counts then (review M5).</summary>
    public bool RoleCountsFromGateway { get; set; }

    private (string Zone, DateTimeOffset Until)? _zone;

    /// <summary>The workspace time zone, cached for 5 minutes so a chat burst does not query it per message.</summary>
    public async Task<string> TimeZoneAsync(DateTimeOffset now, Func<Task<string>> load)
    {
        if (_zone is { } cached && now < cached.Until)
        {
            return cached.Zone;
        }

        var zone = await load();
        _zone = (zone, now.AddMinutes(5));
        return zone;
    }

    /// <summary>True once per 10 minutes: the caller locks invites only then.</summary>
    public bool TryStartRaidLock(DateTimeOffset now)
    {
        lock (_gate)
        {
            if (_lockedAt is { } at && now - at < RaidLock)
            {
                return false;
            }

            _lockedAt = now;
            return true;
        }
    }
}
