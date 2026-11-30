using TroubleCouple.Domain.Common;

namespace TroubleCouple.Domain.Community;

/// <summary>One moderation action on Twitch or Discord, kept as a log (feeds the moderation tiles).</summary>
public sealed class ModerationAction : Entity
{
    private ModerationAction()
    {
    }

    public Guid? MemberId { get; private set; }

    public string Platform { get; private set; } = ModerationPlatforms.Twitch;

    public string Action { get; private set; } = string.Empty;

    public int? DurationSec { get; private set; }

    public string? Reason { get; private set; }

    /// <summary>Null = AutoMod or the system.</summary>
    public Guid? PerformedByUserId { get; private set; }

    public DateTimeOffset PerformedAt { get; private set; }

    public string Result { get; private set; } = ModerationResults.Succeeded;

    public string? Error { get; private set; }

    public static ModerationAction Record(
        Guid? memberId, string platform, string action, int? durationSec, string? reason, Guid? userId, DateTimeOffset now, string result,
        string? error = null) =>
        new()
        {
            MemberId = memberId,
            Platform = AllowedValues.OneOf(platform, ModerationPlatforms.All, nameof(platform)),
            Action = AllowedValues.OneOf(action, ModerationActions.All, nameof(action)),
            DurationSec = durationSec,
            Reason = reason,
            PerformedByUserId = userId,
            PerformedAt = now,
            Result = AllowedValues.OneOf(result, ModerationResults.All, nameof(result)),
            Error = error is { Length: > 500 } ? error[..500] : error,
        };
}
