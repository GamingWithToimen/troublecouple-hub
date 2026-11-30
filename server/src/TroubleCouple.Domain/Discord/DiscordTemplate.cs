using System.Text.RegularExpressions;
using TroubleCouple.Domain.Common;

namespace TroubleCouple.Domain.Discord;

/// <summary>Bot message templates (database.md §5): only known <c>{variables}</c>, 1–2,000 characters.</summary>
public static partial class DiscordTemplate
{
    public const int MaxLength = 2000;

    public const string DefaultGoLive = "Hey {role}! {streamer} is live: **{title}** ({game}). Come hang out 💜";

    /// <summary>Decision D13: the welcome text is editable like the go-live one.</summary>
    public const string DefaultWelcome = "Welcome {member} to the Clubhouse! Say hi in #general 💜";

    public static readonly IReadOnlyList<string> Variables = ["streamer", "title", "game", "role", "link"];

    public static readonly IReadOnlyList<string> WelcomeVariables = ["member"];

    /// <summary>The problems with a template, as sentences for the form; empty when it is fine.</summary>
    public static IReadOnlyList<string> Validate(string? template, IReadOnlyList<string> variables)
    {
        if (string.IsNullOrWhiteSpace(template))
        {
            return ["Write a message first"];
        }

        if (template.Length > MaxLength)
        {
            return ["Keep it under 2,000 characters"];
        }

        var unknown = VariablePattern().Matches(template).Select(m => m.Groups[1].Value).FirstOrDefault(v => !variables.Contains(v));
        return unknown is null ? [] : [$"Unknown variable {{{unknown}}}. Use {List(variables)}."];
    }

    /// <summary>Fills in the variables; a variable without a value stays as typed.</summary>
    public static string Render(string template, IReadOnlyDictionary<string, string> values) =>
        VariablePattern().Replace(template, m => values.TryGetValue(m.Groups[1].Value, out var v) ? v : m.Value);

    /// <summary>Throws for the form field when the template is not valid.</summary>
    public static string Require(string? template, IReadOnlyList<string> variables, string field)
    {
        var errors = Validate(template, variables);
        return errors.Count > 0 ? throw new DomainValidationException(field, errors[0]) : template!.Trim();
    }

    private static string List(IReadOnlyList<string> variables)
    {
        var names = variables.Select(v => $"{{{v}}}").ToList();
        return names.Count == 1 ? names[0] : $"{string.Join(", ", names[..^1])} or {names[^1]}";
    }

    [GeneratedRegex(@"\{([A-Za-z_]+)\}")]
    private static partial Regex VariablePattern();
}

/// <summary>Who a bot message pings: <c>role:&lt;id&gt;</c>, <c>everyone</c> or <c>none</c>. Allowed mentions are always explicit.</summary>
public sealed record DiscordMention(string Kind, string? RoleId)
{
    public const string None = "none";
    public const string Everyone = "everyone";
    public const string RolePrefix = "role:";

    public static DiscordMention Parse(string? value)
    {
        if (value == None)
        {
            return new DiscordMention(None, null);
        }

        if (value == Everyone)
        {
            return new DiscordMention(Everyone, null);
        }

        if (value is not null && value.StartsWith(RolePrefix, StringComparison.Ordinal) && value.Length > RolePrefix.Length && value[RolePrefix.Length..].All(char.IsAsciiDigit))
        {
            return new DiscordMention("role", value[RolePrefix.Length..]);
        }

        throw new DomainValidationException("mention", "Choose a role, @everyone or no mention");
    }

    public string Value => Kind == "role" ? RolePrefix + RoleId : Kind;

    /// <summary>What <c>{role}</c> renders as.</summary>
    public string Text => Kind switch
    {
        "role" => $"<@&{RoleId}>",
        Everyone => "@everyone",
        _ => string.Empty,
    };

    public IReadOnlyList<string> AllowedParse => Kind == Everyone ? ["everyone"] : [];

    public IReadOnlyList<string> AllowedRoles => Kind == "role" ? [RoleId!] : [];

    /// <summary>Users a message may ping (the session reminder); empty for every other kind.</summary>
    public IReadOnlyList<string> AllowedUsers { get; private init; } = [];

    /// <summary>Pings exactly these users and nobody else.</summary>
    public static DiscordMention Users(IReadOnlyList<string> userIds) => new(None, null) { AllowedUsers = userIds };
}
