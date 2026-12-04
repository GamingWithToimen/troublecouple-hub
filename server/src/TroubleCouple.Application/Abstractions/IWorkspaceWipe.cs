namespace TroubleCouple.Application.Abstractions;

/// <summary>
/// Delete workspace (Phase 11): empties every application table in one transaction and puts the seeded rows back
/// (workspace, roles, Discord settings), so the next sign-in starts the setup on a working hub. The migrations history
/// and the Data Protection key ring stay.
/// </summary>
public interface IWorkspaceWipe
{
    Task WipeAsync(CancellationToken cancellationToken);
}
