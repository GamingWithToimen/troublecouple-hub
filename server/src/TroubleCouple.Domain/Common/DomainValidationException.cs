namespace TroubleCouple.Domain.Common;

/// <summary>A rule on user input failed. <see cref="Field"/> is the request field, so the form can show the message under it.</summary>
public sealed class DomainValidationException(string field, string message) : Exception(message)
{
    public string Field { get; } = field;
}
