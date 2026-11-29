using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Discord;
using TroubleCouple.Domain.Integrations;

namespace TroubleCouple.Application.Discord;

/// <summary>Copies the server, its channels and roles into the hub (on connect, every 5 minutes, and on "Sync now").</summary>
public sealed class DiscordRefreshService(IAppDbContext db, IDiscordApi discord, TimeProvider clock)
{
    /// <summary>Default channels by name (B6). Roles are read from the server, never hard-coded.</summary>
    public const string GoLiveChannel = "live-now";
    public const string ScheduleChannel = "stream-schedule";
    public const string ClipChannel = "stream-clips";
    public const string WelcomeChannel = "new-peeps";
    public const string LogChannel = "mod-log";
    public const string PingRole = "Stream Pings";

    public async Task RefreshAsync(string guildId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var info = await discord.GetGuildAsync(guildId, cancellationToken);
        var channels = await discord.GetChannelsAsync(guildId, cancellationToken);
        var roles = await discord.GetRolesAsync(guildId, cancellationToken);
        var counts = await discord.GetRoleMemberCountsAsync(guildId, cancellationToken);

        await db.DiscordGuilds.Where(g => g.GuildId != guildId).ExecuteDeleteAsync(cancellationToken);
        var guild = await db.DiscordGuilds.SingleOrDefaultAsync(g => g.GuildId == guildId, cancellationToken);
        if (guild is null)
        {
            guild = new DiscordGuild { GuildId = guildId };
            db.DiscordGuilds.Add(guild);
        }

        guild.Name = info.Name;
        guild.IconUrl = info.IconUrl;
        guild.BoostTier = info.PremiumTier;
        guild.BoostCount = info.PremiumSubscriptionCount;
        guild.CreatedAtDiscord = info.CreatedAt;
        guild.MemberCount = info.MemberCount;
        guild.ApproximatePresenceCount = info.PresenceCount;
        guild.RefreshedAt = now;

        var existingChannels = await db.DiscordChannels.ToDictionaryAsync(c => c.ChannelId, cancellationToken);
        foreach (var c in channels)
        {
            if (!existingChannels.Remove(c.Id, out var row))
            {
                row = new DiscordChannel { ChannelId = c.Id };
                db.DiscordChannels.Add(row);
            }

            row.Name = c.Name;
            row.Type = c.Type;
            row.ParentId = c.ParentId;
            row.Position = c.Position;
            row.UpdatedAt = now;
        }

        db.DiscordChannels.RemoveRange(existingChannels.Values);

        var existingRoles = await db.DiscordRoles.ToDictionaryAsync(r => r.RoleId, cancellationToken);
        foreach (var r in roles.Where(r => r.Id != guildId)) // the @everyone role has the guild's id
        {
            if (!existingRoles.Remove(r.Id, out var row))
            {
                row = new DiscordRole { RoleId = r.Id };
                db.DiscordRoles.Add(row);
            }

            row.Name = r.Name;
            row.Color = r.Color;
            row.Position = r.Position;
            row.Managed = r.Managed;
            row.SyncedWithTwitch = r.Managed && r.Name.Contains("Twitch", StringComparison.OrdinalIgnoreCase);
            if (counts is not null)
            {
                row.MemberCount = counts.GetValueOrDefault(r.Id);
            }
        }

        db.DiscordRoles.RemoveRange(existingRoles.Values);

        var settings = await db.DiscordNotificationSettings.SingleAsync(cancellationToken);
        settings.Forget([.. channels.Select(c => c.Id)], [.. roles.Select(r => r.Id)]);

        var integration = await db.Integrations.SingleOrDefaultAsync(i => i.Provider == Providers.Discord, cancellationToken);
        integration?.MarkSynced(now);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>B6 defaults: channels found by name, the "Stream Pings" role as the go-live mention.</summary>
    public async Task ApplyDefaultsAsync(CancellationToken cancellationToken)
    {
        var channels = await db.DiscordChannels.AsNoTracking().Where(c => c.Type != DiscordChannelTypes.Category && c.Type != DiscordChannelTypes.Voice).ToListAsync(cancellationToken);
        string? Find(string name) => channels.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase))?.ChannelId;
        var settings = await db.DiscordNotificationSettings.SingleAsync(cancellationToken);
        settings.SetChannels(Find(GoLiveChannel), Find(ScheduleChannel), Find(ClipChannel), Find(WelcomeChannel), Find(LogChannel));
        var pings = await db.DiscordRoles.AsNoTracking().Where(r => r.Name == PingRole).Select(r => r.RoleId).FirstOrDefaultAsync(cancellationToken);
        settings.SetMention(pings is null ? DiscordMention.None : DiscordMention.RolePrefix + pings);
        await db.SaveChangesAsync(cancellationToken);
    }
}
