using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Common;
using TroubleCouple.Application.Integrations;
using TroubleCouple.Domain.Auditing;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Domain.Outbox;

namespace TroubleCouple.Application.Discord;

/// <summary>A server offered in "Choose a server": the user owns it or has Manage Server.</summary>
public sealed record DiscordGuildChoiceDto(string Id, string Name, string? IconUrl, string Role);

/// <summary>Connect and disconnect Discord (api.md §11, integrations.md §2.1). The user's OAuth token is never stored.</summary>
public sealed class DiscordConnectService(IAppDbContext db, IDiscordApi discord, DiscordRefreshService refresh, TimeProvider clock)
{
    public const string NotConfigured = "Discord is not set up on the server yet. Add the Discord app keys to .env.";
    public const string NotConnected = "Discord is not connected. Connect it in Settings.";
    public const string LeaveType = "discord.leave";
    private const long ManageGuild = 0x20;

    public async Task<IReadOnlyList<DiscordGuildChoiceDto>> ListGuildsAsync(string userToken, CancellationToken cancellationToken)
    {
        var guilds = await discord.GetUserGuildsAsync(userToken, cancellationToken);
        return [.. guilds.Where(g => g.Owner || (g.Permissions & ManageGuild) != 0)
            .OrderByDescending(g => g.Owner).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new DiscordGuildChoiceDto(g.Id, g.Name, g.IconUrl, g.Owner ? "Owner" : "Admin"))];
    }

    public Task<DiscordUserToken> ExchangeAsync(string code, CancellationToken cancellationToken) => discord.ExchangeCodeAsync(code, cancellationToken);

    public Task RevokeAsync(string? userToken, CancellationToken cancellationToken) =>
        userToken is null ? Task.CompletedTask : discord.RevokeUserTokenAsync(userToken, cancellationToken);

    /// <summary>The bot was added to <paramref name="guildId"/>: connect, copy the server and apply the B6 defaults.</summary>
    public async Task<string> CompleteInstallAsync(string guildId, Guid userId, CancellationToken cancellationToken)
    {
        await refresh.RefreshAsync(guildId, cancellationToken);
        var name = await db.DiscordGuilds.Where(g => g.GuildId == guildId).Select(g => g.Name).SingleAsync(cancellationToken);
        var integration = await db.Integrations.SingleOrDefaultAsync(i => i.Provider == Providers.Discord, cancellationToken);
        if (integration is null)
        {
            integration = Integration.Create(Providers.Discord);
            db.Integrations.Add(integration);
        }

        var now = clock.GetUtcNow();
        integration.ConnectServer(guildId, name, userId, now);
        db.AuditLog.Add(AuditLogEntry.Record(userId, "integration.connected", now, "integration", Providers.Discord, JsonSerializer.Serialize(new { guildId, name })));
        await db.SaveChangesAsync(cancellationToken);
        await refresh.ApplyDefaultsAsync(cancellationToken, includeMention: true);
        return name;
    }

    /// <summary>The bot ended up in a server the team did not choose: remove it again (best effort).</summary>
    public async Task LeaveWrongServerAsync(string guildId, CancellationToken cancellationToken)
    {
        try
        {
            await discord.LeaveGuildAsync(guildId, cancellationToken);
        }
        catch (Exception e) when (e is DiscordApiException or DiscordNotConnectedException)
        {
            // Nothing more to do; the team can remove it in Discord.
        }
    }

    public async Task DisconnectAsync(Guid userId, bool leaveServer, CancellationToken cancellationToken)
    {
        var integration = await db.Integrations.SingleOrDefaultAsync(i => i.Provider == Providers.Discord, cancellationToken);
        if (integration is not { State: not IntegrationStates.Disconnected })
        {
            return;
        }

        var now = clock.GetUtcNow();
        integration.Disconnect();
        // Posts still waiting would reach a server the team just disconnected (review M7).
        var waiting = await db.OutboxMessages
            .Where(m => m.Type.StartsWith("discord.") && m.Type != LeaveType && m.Status == OutboxStatuses.Pending)
            .ToListAsync(cancellationToken);
        db.OutboxMessages.RemoveRange(waiting);
        if (leaveServer && integration.ExternalAccountId is { } guildId)
        {
            db.OutboxMessages.Add(OutboxMessage.Create(LeaveType, "integration", null, DiscordPosts.Write(new LeavePayload(guildId)), now));
        }

        db.AuditLog.Add(AuditLogEntry.Record(userId, "integration.disconnected", now, "integration", Providers.Discord, JsonSerializer.Serialize(new { leaveServer })));
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IntegrationDto> SyncAsync(CancellationToken cancellationToken)
    {
        var guildId = await ConnectedGuildAsync(db, cancellationToken);
        try
        {
            await DiscordConnection.GuardAsync(db, discord, () => refresh.RefreshAsync(guildId, cancellationToken), cancellationToken);
            await refresh.ApplyDefaultsAsync(cancellationToken);
        }
        catch (DiscordNotConnectedException e)
        {
            throw new ConflictException(e.Message);
        }
        catch (DiscordApiException)
        {
            throw new ConflictException("Discord did not answer. Try again in a moment.");
        }

        return IntegrationsService.ToDto(await db.Integrations.AsNoTracking().SingleAsync(i => i.Provider == Providers.Discord, cancellationToken));
    }

    /// <summary>The connected server's id, or a 409 with the sentence every Discord page shows.</summary>
    public static async Task<string> ConnectedGuildAsync(IAppDbContext db, CancellationToken cancellationToken)
    {
        var integration = await db.Integrations.AsNoTracking().SingleOrDefaultAsync(i => i.Provider == Providers.Discord, cancellationToken);
        return integration is { State: not IntegrationStates.Disconnected, ExternalAccountId: { } id } ? id : throw new ConflictException(NotConnected);
    }

    public sealed record LeavePayload(string GuildId);
}

/// <summary>"Also remove TC Bot from the server" on disconnect.</summary>
public sealed class DiscordLeaveHandler(IDiscordApi discord) : IOutboxHandler
{
    public string Type => DiscordConnectService.LeaveType;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = DiscordPosts.ReadAs<DiscordConnectService.LeavePayload>(message);
        try
        {
            await discord.LeaveGuildAsync(payload.GuildId, cancellationToken);
        }
        catch (DiscordNotConnectedException)
        {
            // Already gone from the server.
        }
    }
}
