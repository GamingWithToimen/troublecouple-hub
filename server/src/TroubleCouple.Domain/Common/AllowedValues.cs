namespace TroubleCouple.Domain.Common;

public static class AllowedValues
{
    /// <summary>Text-backed enums (database.md §1): the value must be one of the allowed set.</summary>
    public static string OneOf(string? value, IReadOnlyCollection<string> allowed, string paramName) =>
        value is not null && allowed.Contains(value)
            ? value
            : throw new ArgumentException($"'{value}' is not one of: {string.Join(", ", allowed)}.", paramName);
}
