using TroubleCouple.Domain.Common;

namespace TroubleCouple.Domain.Sessions;

/// <summary>
/// A gaming session with the community (database.md §3.6). Capacity lives here: joins fill the slots, then the waitlist;
/// a leave promotes waitlist number 1. The service calls these inside a transaction that locks the session row.
/// </summary>
public sealed class GamingSession : Entity, IAuditable
{
    public const int TitleMaxLength = 80;
    public const int NotesMaxLength = 500;
    public const int ResultMaxLength = 200;
    public const int MinPlayers = 2;
    public const int MaxPlayersLimit = 32;
    public static readonly TimeSpan SoonWindow = TimeSpan.FromHours(12);

    private readonly List<SessionParticipant> _participants = [];

    private GamingSession()
    {
    }

    public Guid CategoryId { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public DateTimeOffset StartsAt { get; private set; }

    public string Platform { get; private set; } = SessionPlatforms.Pc;

    public int MaxPlayers { get; private set; }

    public Guid HostUserId { get; private set; }

    public string? VoiceChannelId { get; private set; }

    public string Audience { get; private set; } = SessionAudiences.Everyone;

    public string? Notes { get; private set; }

    public string Status { get; private set; } = SessionStatuses.Scheduled;

    public string? ResultText { get; private set; }

    /// <summary>The MVP is one of the joined players: a member or a hub user (decision D12).</summary>
    public Guid? MvpParticipantId { get; private set; }

    public string? DiscordMessageId { get; private set; }

    public DateTimeOffset? ReminderSentAt { get; private set; }

    public uint Version { get; private set; }

    /// <summary>The ETag: bumped by the team's own changes (edit, cancel, result), not by the Discord post id or joins.</summary>
    public int Revision { get; private set; } = 1;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public IReadOnlyList<SessionParticipant> Participants => _participants;

    public int JoinedCount => _participants.Count(p => p.Status == ParticipantStatuses.Joined);

    public int WaitingCount => _participants.Count(p => p.Status == ParticipantStatuses.Waitlisted);

    public static GamingSession Create(
        Guid categoryId, string? title, DateTimeOffset startsAt, string? platform, int maxPlayers, Guid hostUserId, string? voiceChannelId, string? audience,
        string? notes, DateTimeOffset now)
    {
        var s = new GamingSession { HostUserId = hostUserId };
        s.Apply(categoryId, title, startsAt, platform, maxPlayers, voiceChannelId, audience, notes, now);
        return s;
    }

    /// <summary>Edit (D12). Raising max players promotes from the waitlist; the promoted players are returned.</summary>
    public IReadOnlyList<SessionParticipant> Edit(
        Guid categoryId, string? title, DateTimeOffset startsAt, string? platform, int maxPlayers, string? voiceChannelId, string? audience, string? notes,
        DateTimeOffset now)
    {
        EnsureOpen(now);
        if (maxPlayers < JoinedCount)
        {
            throw new DomainValidationException("maxPlayers", $"{JoinedCount} players already joined. Keep at least {JoinedCount} slots.");
        }

        var moved = startsAt != StartsAt;
        Apply(categoryId, title, startsAt, platform, maxPlayers, voiceChannelId, audience, notes, now);
        if (moved)
        {
            ReminderSentAt = null; // a new start time gets its own reminder (review M2)
        }

        Revision++;
        var promoted = new List<SessionParticipant>();
        while (JoinedCount < MaxPlayers && Waiting().FirstOrDefault() is { } next)
        {
            next.Promote();
            promoted.Add(next);
        }

        Renumber();
        return promoted;
    }

    /// <summary>Cancel; a session that already started (or was cancelled) is refused like a join (review M1).</summary>
    public void Cancel(DateTimeOffset now)
    {
        EnsureOpen(now);
        Status = SessionStatuses.Cancelled;
        Revision++;
    }

    public bool IsPast(DateTimeOffset now) => Status != SessionStatuses.Cancelled && StartsAt <= now;

    public string ShownStatus(DateTimeOffset now) =>
        JoinedCount >= MaxPlayers ? SessionShownStatuses.Full : StartsAt - now < SoonWindow ? SessionShownStatuses.Soon : SessionShownStatuses.Open;

    public JoinResult Join(Guid? memberId, Guid? userId, string source, DateTimeOffset now)
    {
        EnsureOpen(now);
        if (_participants.FirstOrDefault(p => p.Is(memberId, userId)) is { } existing)
        {
            return new JoinResult(existing.Status, existing.WaitlistPosition, false);
        }

        int? position = JoinedCount < MaxPlayers ? null : WaitingCount + 1;
        var participant = SessionParticipant.Create(Id, memberId, userId, AllowedValues.OneOf(source, ParticipantSources.All, nameof(source)), now, position);
        _participants.Add(participant);
        return new JoinResult(participant.Status, position, true);
    }

    public LeaveResult Leave(Guid? memberId, Guid? userId, DateTimeOffset now)
    {
        EnsureOpen(now);
        if (_participants.FirstOrDefault(p => p.Is(memberId, userId)) is not { } leaving)
        {
            return new LeaveResult(false, null);
        }

        _participants.Remove(leaving);
        SessionParticipant? promoted = null;
        if (leaving.Status == ParticipantStatuses.Joined && JoinedCount < MaxPlayers && Waiting().FirstOrDefault() is { } next)
        {
            next.Promote();
            promoted = next;
        }

        Renumber();
        return new LeaveResult(true, promoted);
    }

    /// <summary>Result text and MVP for a past session (D12); saving it marks the session completed.</summary>
    public void SetResult(string? text, Guid? mvpParticipantId, DateTimeOffset now)
    {
        if (Status == SessionStatuses.Cancelled)
        {
            throw new DomainConflictException("This session was cancelled.");
        }

        if (StartsAt > now)
        {
            throw new DomainConflictException("Add the result once the session has started.");
        }

        var trimmed = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        if (trimmed is { Length: > ResultMaxLength })
        {
            throw new DomainValidationException("result", $"Keep the result under {ResultMaxLength} characters");
        }

        if (mvpParticipantId is { } mvp && !_participants.Any(p => p.Id == mvp && p.Status == ParticipantStatuses.Joined))
        {
            throw new DomainValidationException("mvp", "Pick one of the players");
        }

        ResultText = trimmed;
        MvpParticipantId = mvpParticipantId;
        Status = SessionStatuses.Completed;
        Revision++;
    }

    public void SetDiscordMessage(string? messageId) => DiscordMessageId = messageId;

    public void MarkReminded(DateTimeOffset now) => ReminderSentAt ??= now;

    private IEnumerable<SessionParticipant> Waiting() =>
        _participants.Where(p => p.Status == ParticipantStatuses.Waitlisted).OrderBy(p => p.WaitlistPosition).ThenBy(p => p.JoinedAt);

    private void Renumber()
    {
        var i = 1;
        foreach (var p in Waiting().ToList())
        {
            p.MoveTo(i++);
        }
    }

    private void EnsureOpen(DateTimeOffset now)
    {
        if (Status == SessionStatuses.Cancelled)
        {
            throw new DomainConflictException("This session was cancelled.");
        }

        if (StartsAt <= now)
        {
            throw new DomainConflictException("This session already started.");
        }
    }

    private void Apply(
        Guid categoryId, string? title, DateTimeOffset startsAt, string? platform, int maxPlayers, string? voiceChannelId, string? audience, string? notes,
        DateTimeOffset now)
    {
        var t = title?.Trim() ?? string.Empty;
        if (t.Length is 0 or > TitleMaxLength)
        {
            throw new DomainValidationException("title", t.Length == 0 ? "Add a title for the session" : $"Keep the title under {TitleMaxLength} characters");
        }

        if (startsAt <= now)
        {
            throw new DomainValidationException("startsAt", "Pick a future date");
        }

        if (maxPlayers is < MinPlayers or > MaxPlayersLimit)
        {
            throw new DomainValidationException("maxPlayers", $"Pick between {MinPlayers} and {MaxPlayersLimit} players");
        }

        if (platform is null || !SessionPlatforms.All.Contains(platform))
        {
            throw new DomainValidationException("platform", "Pick a platform");
        }

        if (audience is null || !SessionAudiences.All.Contains(audience))
        {
            throw new DomainValidationException("audience", "Pick who can join");
        }

        var n = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (n is { Length: > NotesMaxLength })
        {
            throw new DomainValidationException("notes", $"Keep the notes under {NotesMaxLength} characters");
        }

        CategoryId = categoryId;
        Title = t;
        StartsAt = startsAt;
        Platform = platform;
        MaxPlayers = maxPlayers;
        VoiceChannelId = string.IsNullOrWhiteSpace(voiceChannelId) ? null : voiceChannelId;
        Audience = audience;
        Notes = n;
    }
}
