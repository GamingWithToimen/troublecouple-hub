namespace TroubleCouple.Integrations.Twitch;

/// <summary>The Twitch application (Twitch__ClientId / Twitch__ClientSecret in .env).</summary>
public sealed class TwitchOptions
{
    public const string SectionName = "Twitch";

    public string ClientId { get; set; } = string.Empty;

    public string ClientSecret { get; set; } = string.Empty;
}
