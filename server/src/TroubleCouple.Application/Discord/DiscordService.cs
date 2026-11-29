using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Auditing;
using TroubleCouple.Domain.Discord;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Discord;

public sealed record DiscordServerDto(
    string Name, string? IconUrl, string GuildId, int BoostTier, int BoostCount, DateTimeOffset CreatedAt, int Members, int Online, int JoinedThisWeek, int LeftThisWeek);

public sealed record DiscordDayDto(DateOnly Date, int Messages);

public sealed record DiscordActivityDto(IReadOnlyList<DiscordDayDto> Days, int Online, int MessagesToday);

public sealed record DiscordChannelDto(string Id, string Name, string Type, int MessagesToday, int Share, int InVoice);

public sealed record DiscordChannelGroupDto(string Category, bool Voice, IReadOnlyList<DiscordChannelDto> Channels);

public sealed record DiscordRecentMessageDto(string Author, bool Bot, string Channel, string Text, DateTimeOffset At);

public sealed record DiscordRoleDto(string Id, string Name, string Color, int Members, bool Managed, bool SyncedWithTwitch);

public sealed record DiscordModulesDto(bool GoLiveAlerts, bool ClipFeed, bool WelcomeMessages, bool SubscriberRoleSync, bool BirthdayShoutouts);

public sealed record DiscordBotDto(string State, string? Username, string Version, DateTimeOffset? UpSince, int? LatencyMs, DiscordModulesDto Modules);

public sealed record DiscordModulesRequest(bool? GoLiveAlerts, bool? ClipFeed, bool? WelcomeMessages, bool? SubscriberRoleSync, bool? BirthdayShoutouts);

public sealed record DiscordLogDto(string Action, string? Details, DateTimeOffset At);

/// <summary>The Discord page (api.md §9). Every read answers 409 "Discord is not connected" while it is not.</summary>
public sealed class DiscordService(IAppDbContext db, DiscordActivityTracker tracker, IDiscordGateway gateway, IDiscordBotControl bot, TimeProvider clock)
{
    public async Task<DiscordServerDto> ServerAsync(CancellationToken cancellationToken)
    {
        var guild = await GuildAsync(cancellationToken);
        var today = await TodayAsync(cancellationToken);
        var week = await db.DiscordDailyStats.AsNoTracking().Where(d => d.Date > today.AddDays(-7) && d.Date <= today).ToListAsync(cancellationToken);
        return new DiscordServerDto(
            guild.Name, guild.IconUrl, guild.GuildId, guild.BoostTier, guild.BoostCount, guild.CreatedAtDiscord, guild.MemberCount, guild.ApproximatePresenceCount,
            week.Sum(d => d.Joins), week.Sum(d => d.Leaves));
    }

    public async Task<DiscordActivityDto> ActivityAsync(int days, CancellationToken cancellationToken)
    {
        var guild = await GuildAsync(cancellationToken);
        days = Math.Clamp(days, 7, 30);
        var today = await TodayAsync(cancellationToken);
        var from = today.AddDays(1 - days);
        var rows = await db.DiscordDailyStats.AsNoTracking().Where(d => d.Date >= from && d.Date <= today).ToDictionaryAsync(d => d.Date, d => d.Messages, cancellationToken);
        var series = Enumerable.Range(0, days).Select(i => from.AddDays(i)).Select(d => new DiscordDayDto(d, rows.GetValueOrDefault(d))).ToList();
        return new DiscordActivityDto(series, guild.ApproximatePresenceCount, rows.GetValueOrDefault(today));
    }

    public async Task<IReadOnlyList<DiscordChannelGroupDto>> ChannelsAsync(CancellationToken cancellationToken)
    {
        await GuildAsync(cancellationToken);
        var today = await TodayAsync(cancellationToken);
        var channels = await db.DiscordChannels.AsNoTracking().OrderBy(c => c.Position).ToListAsync(cancellationToken);
        var counts = await db.DiscordChannelDailyStats.AsNoTracking().Where(s => s.Date == today).ToDictionaryAsync(s => s.ChannelId, s => s.Messages, cancellationToken);
        var busiest = Math.Max(1, counts.Values.DefaultIfEmpty(0).Max());
        var categories = channels.Where(c => c.Type == DiscordChannelTypes.Category).ToList();
        var live = tracker.VoiceCounts;
        DiscordChannelDto Item(DiscordChannel c)
        {
            var n = counts.GetValueOrDefault(c.ChannelId);
            return new DiscordChannelDto(c.ChannelId, c.Name, c.Type, n, (int)Math.Round(n * 100.0 / busiest), live.TryGetValue(c.ChannelId, out var v) ? v : c.VoiceMemberCount);
        }

        bool IsVoice(DiscordChannel c) => c.Type is DiscordChannelTypes.Voice or DiscordChannelTypes.Stage;
        var groups = new List<DiscordChannelGroupDto>();
        foreach (var (name, members) in categories.Select(cat => (cat.Name, channels.Where(c => c.ParentId == cat.ChannelId).ToList()))
                     .Prepend(("Text", channels.Where(c => c.ParentId is null && c.Type != DiscordChannelTypes.Category && !IsVoice(c)).ToList()))
                     .Append(("Voice", channels.Where(c => c.ParentId is null && IsVoice(c)).ToList())))
        {
            if (members.Count == 0)
            {
                continue;
            }

            // A category is shown as voice when it holds only voice channels (prototype "Voice" group).
            groups.Add(new DiscordChannelGroupDto(name, members.All(IsVoice), [.. members.Select(Item)]));
        }

        return groups;
    }

    public async Task<IReadOnlyList<DiscordRecentMessageDto>> RecentAsync(CancellationToken cancellationToken)
    {
        await GuildAsync(cancellationToken);
        var names = await db.DiscordChannels.AsNoTracking().ToDictionaryAsync(c => c.ChannelId, c => c.Name, cancellationToken);
        return [.. tracker.Recent.Select(m => new DiscordRecentMessageDto(m.Author, m.Bot, names.GetValueOrDefault(m.ChannelId, "unknown"), m.Text, m.At))];
    }

    public async Task<IReadOnlyList<DiscordRoleDto>> RolesAsync(CancellationToken cancellationToken)
    {
        await GuildAsync(cancellationToken);
        var sync = await db.DiscordBotModules.AsNoTracking().Select(m => m.SubscriberRoleSync).SingleAsync(cancellationToken);
        var roles = await db.DiscordRoles.AsNoTracking().OrderByDescending(r => r.Position).ToListAsync(cancellationToken);
        return [.. roles.Select(r => new DiscordRoleDto(
            r.RoleId, r.Name, "#" + r.Color.ToString("x6", CultureInfo.InvariantCulture), r.MemberCount, r.Managed, sync && r.SyncedWithTwitch))];
    }

    public async Task<DiscordBotDto> BotAsync(CancellationToken cancellationToken)
    {
        await GuildAsync(cancellationToken);
        var m = await db.DiscordBotModules.AsNoTracking().SingleAsync(cancellationToken);
        var s = gateway.Status;
        return new DiscordBotDto(s.State, s.Username, s.Version, s.ConnectedSince, s.LatencyMs,
            new DiscordModulesDto(m.GoLiveAlerts, m.ClipFeed, m.WelcomeMessages, m.SubscriberRoleSync, m.BirthdayShoutouts));
    }

    public async Task<DiscordBotDto> SetModulesAsync(DiscordModulesRequest r, Guid userId, CancellationToken cancellationToken)
    {
        await GuildAsync(cancellationToken);
        var modules = await db.DiscordBotModules.SingleAsync(cancellationToken);
        modules.Set(r.GoLiveAlerts, r.ClipFeed, r.WelcomeMessages, r.SubscriberRoleSync, r.BirthdayShoutouts);
        db.AuditLog.Add(AuditLogEntry.Record(userId, "discord.module_changed", clock.GetUtcNow(), "discord_bot", null, JsonSerializer.Serialize(r, JsonOptions)));
        await db.SaveChangesAsync(cancellationToken);
        return await BotAsync(cancellationToken);
    }

    public async Task RestartAsync(Guid userId, CancellationToken cancellationToken)
    {
        await GuildAsync(cancellationToken);
        db.AuditLog.Add(AuditLogEntry.Record(userId, "discord.bot_restarted", clock.GetUtcNow(), "discord_bot"));
        await db.SaveChangesAsync(cancellationToken);
        await bot.RestartAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DiscordLogDto>> LogsAsync(int limit, CancellationToken cancellationToken)
    {
        await GuildAsync(cancellationToken);
        return await db.AuditLog.AsNoTracking().Where(a => a.Action.StartsWith("discord."))
            .OrderByDescending(a => a.OccurredAt).ThenByDescending(a => a.Id).Take(Math.Clamp(limit, 1, 100))
            .Select(a => new DiscordLogDto(a.Action, a.DetailsJson, a.OccurredAt)).ToListAsync(cancellationToken);
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    private async Task<DiscordGuild> GuildAsync(CancellationToken cancellationToken)
    {
        var guildId = await DiscordConnectService.ConnectedGuildAsync(db, cancellationToken);
        return await db.DiscordGuilds.AsNoTracking().SingleOrDefaultAsync(g => g.GuildId == guildId, cancellationToken)
            ?? throw new Common.ConflictException(DiscordConnectService.NotConnected);
    }

    private async Task<DateOnly> TodayAsync(CancellationToken cancellationToken)
    {
        var zone = await db.Workspaces.AsNoTracking().Select(w => w.TimeZone).FirstAsync(cancellationToken);
        return WorkspaceTime.ToLocal(clock.GetUtcNow(), zone).Date;
    }
}
