namespace TroubleCouple.Integrations.Discord;

/// <summary>The Discord application "TC Bot" (Discord__* in .env). Without a bot token the hub runs and Discord stays off.</summary>
public sealed class DiscordOptions
{
    public const string SectionName = "Discord";

    public string ClientId { get; set; } = string.Empty;

    public string ClientSecret { get; set; } = string.Empty;

    public string BotToken { get; set; } = string.Empty;

    public string RedirectUri { get; set; } = string.Empty;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret) && !string.IsNullOrWhiteSpace(BotToken) && !string.IsNullOrWhiteSpace(RedirectUri);
}
