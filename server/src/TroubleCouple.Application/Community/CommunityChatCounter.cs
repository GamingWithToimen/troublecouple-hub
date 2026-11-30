using TroubleCouple.Application.Abstractions;

namespace TroubleCouple.Application.Community;

/// <summary>Chat messages per Twitch user, counted in memory and written once a minute. Only counts: the text is never kept (D17).</summary>
public sealed class CommunityChatCounter
{
    private readonly Lock _gate = new();
    private Dictionary<string, (string Login, string Name, int Count, DateTimeOffset Last)> _counts = [];

    public void Add(string? userId, string? login, string? name, DateTimeOffset at)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return;
        }

        lock (_gate)
        {
            var current = _counts.GetValueOrDefault(userId);
            _counts[userId] = (login ?? current.Login ?? userId, name ?? current.Name ?? login ?? userId, current.Count + 1, at > current.Last ? at : current.Last);
        }
    }

    public async Task FlushAsync(IAppDbContext db, CancellationToken cancellationToken)
    {
        Dictionary<string, (string Login, string Name, int Count, DateTimeOffset Last)> counts;
        lock (_gate)
        {
            counts = _counts;
            _counts = [];
        }

        if (counts.Count == 0)
        {
            return;
        }

        try
        {
            await CommunityMembers.SaveRetryingConflictAsync(db, async ct =>
            {
                var broadcaster = await CommunityMembers.BroadcasterIdAsync(db, ct);
                foreach (var (userId, c) in counts.Where(kv => kv.Key != broadcaster))
                {
                    var member = await CommunityMembers.TwitchAsync(db, userId, c.Login, c.Name, c.Last, ct);
                    member.RecordChat(c.Count, c.Last);
                }

                await db.SaveChangesAsync(ct);
            }, cancellationToken);
        }
        catch
        {
            lock (_gate)
            {
                foreach (var (userId, c) in counts)
                {
                    var now = _counts.GetValueOrDefault(userId);
                    _counts[userId] = (c.Login, c.Name, c.Count + now.Count, now.Last > c.Last ? now.Last : c.Last);
                }
            }

            throw;
        }
    }
}
