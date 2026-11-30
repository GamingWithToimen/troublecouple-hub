using TroubleCouple.Domain.Common;

namespace TroubleCouple.Domain.Community;

/// <summary>A private, team-only note on a member.</summary>
public sealed class MemberNote : Entity
{
    public const int MaxLength = 500;

    private MemberNote()
    {
    }

    public Guid MemberId { get; private set; }

    public Guid? AuthorUserId { get; private set; }

    public string Body { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public static MemberNote Create(Guid memberId, Guid? authorUserId, string? body, DateTimeOffset now)
    {
        var trimmed = body?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            throw new DomainValidationException("body", "Write a note first");
        }

        if (trimmed.Length > MaxLength)
        {
            throw new DomainValidationException("body", "Keep notes under 500 characters");
        }

        return new MemberNote { MemberId = memberId, AuthorUserId = authorUserId, Body = trimmed, CreatedAt = now };
    }
}
