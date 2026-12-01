namespace TroubleCouple.Domain.Common;

/// <summary>The request is valid but the current state refuses it (answered as 409 with the message as title).</summary>
public sealed class DomainConflictException(string message) : Exception(message);
