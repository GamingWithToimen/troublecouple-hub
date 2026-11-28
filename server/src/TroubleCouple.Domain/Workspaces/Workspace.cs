using TroubleCouple.Domain.Common;

namespace TroubleCouple.Domain.Workspaces;

/// <summary>The single workspace: one Twitch channel, one Discord server (database.md §3.1).</summary>
public sealed class Workspace : Entity, IAuditable
{
    public const int NameMaxLength = 80;

    private Workspace(string name, string timeZone, string twitchChannelLogin)
    {
        Name = name;
        TimeZone = timeZone;
        TwitchChannelLogin = twitchChannelLogin;
    }

    public string Name { get; private set; }

    /// <summary>IANA time zone used for "today", calendar days and rollups.</summary>
    public string TimeZone { get; private set; }

    public string TwitchChannelLogin { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static Workspace Create(string name, string timeZone, string twitchChannelLogin) =>
        new(
            Guard.RequiredText(name, NameMaxLength, nameof(name)),
            Guard.TimeZoneId(timeZone, nameof(timeZone)),
            Guard.TwitchLogin(twitchChannelLogin, nameof(twitchChannelLogin)));

    public void Rename(string name) => Name = Guard.RequiredText(name, NameMaxLength, nameof(name));

    /// <summary>The channel login as Twitch reports it at sign-in (it can change on Twitch).</summary>
    public void UseTwitchChannel(string login) => TwitchChannelLogin = Guard.TwitchLogin(login, nameof(login));
}
