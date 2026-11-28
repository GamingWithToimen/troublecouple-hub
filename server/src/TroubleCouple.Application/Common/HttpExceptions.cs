namespace TroubleCouple.Application.Common;

/// <summary>The resource does not exist (or was deleted): 404.</summary>
public sealed class NotFoundException(string title) : Exception(title);

/// <summary>The request no longer fits the current state, for example editing a cancelled stream: 409.</summary>
public sealed class ConflictException(string title) : Exception(title);

/// <summary>If-Match did not match: someone else changed the resource first (api.md §1): 412.</summary>
public sealed class PreconditionFailedException(string title) : Exception(title);
