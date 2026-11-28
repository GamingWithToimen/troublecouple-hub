using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;

namespace TroubleCouple.Application.Workspaces;

public sealed record WorkspaceDto(string Name, string TimeZone, string TwitchChannelLogin);

/// <summary>Reads the single workspace (database.md §1: exactly one row, seeded by the first migration).</summary>
public sealed class WorkspaceService(IAppDbContext db)
{
    public async Task<WorkspaceDto> GetAsync(CancellationToken cancellationToken) =>
        await db.Workspaces
            .AsNoTracking()
            .Select(w => new WorkspaceDto(w.Name, w.TimeZone, w.TwitchChannelLogin))
            .SingleOrDefaultAsync(cancellationToken)
        ?? throw new InvalidOperationException("The workspace row is missing; apply the database migrations.");
}
