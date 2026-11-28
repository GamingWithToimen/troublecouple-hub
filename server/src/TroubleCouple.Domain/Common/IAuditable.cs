namespace TroubleCouple.Domain.Common;

/// <summary>Timestamps maintained by the persistence layer on every save (UTC).</summary>
public interface IAuditable
{
    DateTimeOffset CreatedAt { get; set; }

    DateTimeOffset UpdatedAt { get; set; }
}
