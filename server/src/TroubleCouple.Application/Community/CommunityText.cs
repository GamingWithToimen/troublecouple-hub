using System.Text.Json;
using TroubleCouple.Domain.Community;

namespace TroubleCouple.Application.Community;

/// <summary>Activity wording from the prototype: "{name} followed" in the feed, "Followed" in the member drawer.</summary>
public static class CommunityText
{
    public static string Feed(string type, string actor, string data) => $"{actor} {Describe(type, data)}";

    public static string Drawer(string type, string data)
    {
        var text = Describe(type, data);
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    public static string Tier(string? tier) => tier switch
    {
        "2000" => "Tier 2",
        "3000" => "Tier 3",
        _ => "Tier 1",
    };

    private static string Describe(string type, string data)
    {
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(data) ? "{}" : data);
        var d = doc.RootElement;
        int Number(string name) => d.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
        string? Text(string name) => d.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        return type switch
        {
            ActivityTypes.Follow => "followed",
            ActivityTypes.Subscribe => $"subscribed ({Tier(Text("tier"))})",
            ActivityTypes.Resubscribe => $"resubscribed for {Number("months")} months",
            ActivityTypes.GiftSubs => Number("count") == 1 ? "gifted 1 sub" : $"gifted {Number("count")} subs",
            ActivityTypes.Raid => $"raided with {Number("viewers")} viewers",
            ActivityTypes.DiscordJoin => "joined the Discord",
            _ => type,
        };
    }
}
