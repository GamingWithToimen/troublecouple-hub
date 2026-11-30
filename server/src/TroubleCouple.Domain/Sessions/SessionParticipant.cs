using TroubleCouple.Domain.Common;

namespace TroubleCouple.Domain.Sessions;

/// <summary>A player or waitlisted player: a community member (Discord button) or a hub user (team member), never both.</summary>
public sealed class SessionParticipant : Entity
{
    private SessionParticipant()
    {
    }

    public Guid SessionId { get; private set; }

    public Guid? MemberId { get; private set; }

    public Guid? UserId { get; private set; }

    public string Status { get; private set; } = ParticipantStatuses.Joined;

    public int? WaitlistPosition { get; private set; }

    public DateTimeOffset JoinedAt { get; private set; }

    public string Source { get; private set; } = ParticipantSources.Hub;

    internal static SessionParticipant Create(Guid sessionId, Guid? memberId, Guid? userId, string source, DateTimeOffset now, int? waitlistPosition) =>
        new()
        {
            SessionId = sessionId,
            MemberId = memberId,
            UserId = userId,
            Source = source,
            JoinedAt = now,
            Status = waitlistPosition is null ? ParticipantStatuses.Joined : ParticipantStatuses.Waitlisted,
            WaitlistPosition = waitlistPosition,
        };

    internal bool Is(Guid? memberId, Guid? userId) => memberId is not null ? MemberId == memberId : userId is not null && UserId == userId;

    internal void Promote()
    {
        Status = ParticipantStatuses.Joined;
        WaitlistPosition = null;
    }

    internal void MoveTo(int position) => WaitlistPosition = position;
}
