namespace TroubleCouple.Domain.Common;

/// <summary>Base for entities with a UUID v7 primary key, generated in .NET so inserts stay index-friendly.</summary>
public abstract class Entity
{
    public Guid Id { get; protected init; } = Guid.CreateVersion7();
}
