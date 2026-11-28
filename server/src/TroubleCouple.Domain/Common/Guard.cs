using System.Text.RegularExpressions;

namespace TroubleCouple.Domain.Common;

/// <summary>Small validation helpers shared by domain entities.</summary>
public static partial class Guard
{
    public static string RequiredText(string? value, int maxLength, string paramName)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            throw new ArgumentException("A value is required.", paramName);
        }

        if (trimmed.Length > maxLength)
        {
            throw new ArgumentException($"Use at most {maxLength} characters.", paramName);
        }

        return trimmed;
    }

    public static string TimeZoneId(string? value, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value) || !TimeZoneInfo.TryFindSystemTimeZoneById(value, out _))
        {
            throw new ArgumentException($"'{value}' is not a known IANA time zone.", paramName);
        }

        return value;
    }

    /// <summary>Twitch logins are 4–25 characters: letters, digits and underscores.</summary>
    public static string TwitchLogin(string? value, string paramName)
    {
        if (value is null || !TwitchLoginPattern().IsMatch(value))
        {
            throw new ArgumentException("Use 4–25 letters, digits or underscores.", paramName);
        }

        return value.ToLowerInvariant();
    }

    [GeneratedRegex("^[A-Za-z0-9_]{4,25}$")]
    private static partial Regex TwitchLoginPattern();
}
