namespace TroubleCouple.Application.Sessions;

/// <summary>The session form (date and time in workspace time). <see cref="AddMe"/> is only read on create.</summary>
public sealed record SessionRequest(
    Guid? CategoryId, string? Title, string? Date, string? Time, string? Platform, int MaxPlayers, string? VoiceChannelId, string? Audience, string? Notes,
    bool AddMe = false);

public sealed record SessionResultRequest(string? Result, Guid? MvpParticipantId);

public sealed record SessionGameDto(Guid Id, string Name, string BoxArtUrl);

public sealed record SessionHostDto(Guid Id, string Name);

public sealed record SessionVoiceDto(string Id, string Name);

public sealed record SessionPlayerDto(string Name, string? AvatarUrl);

public sealed record SessionNameDto(string Name);

public sealed record SessionJoinDto(string Status, int? Position);

/// <summary>A session card (Upcoming, Joined by me) or a past row (with result and MVP).</summary>
public record SessionCardDto
{
    public Guid Id { get; init; }

    public string Title { get; init; } = string.Empty;

    public SessionGameDto Game { get; init; } = null!;

    public DateTimeOffset StartsAt { get; init; }

    public string Platform { get; init; } = string.Empty;

    public int MaxPlayers { get; init; }

    public int Joined { get; init; }

    public int Waiting { get; init; }

    public string Status { get; init; } = string.Empty;

    public string ShownStatus { get; init; } = string.Empty;

    public SessionHostDto Host { get; init; } = null!;

    public SessionVoiceDto? Voice { get; init; }

    public string Audience { get; init; } = string.Empty;

    public string? Notes { get; init; }

    /// <summary>The first 8 joined players.</summary>
    public IReadOnlyList<SessionPlayerDto> Players { get; init; } = [];

    /// <summary>"joined", "waitlisted" or null for the signed-in user.</summary>
    public string? Me { get; init; }

    public int? MyPosition { get; init; }

    public string? Result { get; init; }

    public SessionNameDto? Mvp { get; init; }
}

public sealed record SessionParticipantDto(Guid ParticipantId, string Name, string? AvatarUrl, bool Host, bool Me, string Source);

public sealed record SessionWaitDto(Guid ParticipantId, string Name, int Position);

/// <summary>The detail modal: the card plus every player, the waitlist and the link to the Discord post.</summary>
public sealed record SessionDetailDto : SessionCardDto
{
    public string Etag { get; init; } = string.Empty;

    public IReadOnlyList<SessionParticipantDto> PlayersAll { get; init; } = [];

    public IReadOnlyList<SessionWaitDto> Waitlist { get; init; } = [];

    public string? DiscordUrl { get; init; }
}

/// <summary>A session on the stream calendar (api.md §6 <c>sessions</c>).</summary>
public sealed record SessionCalendarDto(Guid Id, string Title, string Game, DateTimeOffset StartsAt);
