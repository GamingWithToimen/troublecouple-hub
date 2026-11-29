using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Auditing;
using TroubleCouple.Domain.Discord;
using TroubleCouple.Domain.Outbox;

namespace TroubleCouple.Application.Discord;

public sealed record DiscordModerationDto(bool AutomodFilter, bool BlockUnknownLinks, bool CapsFilter, bool RaidProtection, bool SlowModeGeneral, string VerificationLevel);

/// <summary>Moderation tools for the server (D11). Saving queues one <c>discord.moderation.apply</c>; caps and raid protection are bot-side.</summary>
public sealed class DiscordModerationService(IAppDbContext db, TimeProvider clock)
{
    public const string Type = "discord.moderation.apply";

    public async Task<DiscordModerationDto> GetAsync(CancellationToken cancellationToken)
    {
        await DiscordConnectService.ConnectedGuildAsync(db, cancellationToken);
        return ToDto(await db.DiscordModerationSettings.AsNoTracking().SingleAsync(cancellationToken));
    }

    public async Task<DiscordModerationDto> SaveAsync(DiscordModerationDto r, Guid userId, CancellationToken cancellationToken)
    {
        await DiscordConnectService.ConnectedGuildAsync(db, cancellationToken);
        var settings = await db.DiscordModerationSettings.SingleAsync(cancellationToken);
        settings.Update(r.AutomodFilter, r.BlockUnknownLinks, r.CapsFilter, r.RaidProtection, r.SlowModeGeneral, r.VerificationLevel ?? string.Empty);
        var now = clock.GetUtcNow();
        if (!await db.OutboxMessages.AnyAsync(m => m.Type == Type && m.Status == OutboxStatuses.Pending, cancellationToken))
        {
            db.OutboxMessages.Add(OutboxMessage.Create(Type, null, null, "{}", now));
        }

        db.AuditLog.Add(AuditLogEntry.Record(userId, "discord.moderation_changed", now, "discord_guild", null, JsonSerializer.Serialize(r)));
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(settings);
    }

    public static DiscordModerationDto ToDto(DiscordModerationSettings s) => new(
        s.AutomodFilter, s.BlockUnknownLinks, s.CapsFilter, s.RaidProtection, s.SlowModeGeneral,
        DiscordVerificationLevels.ByName.Single(kv => kv.Value == s.VerificationLevel).Key);
}

/// <summary>Applies the current moderation settings to Discord (always the latest, so merged saves are fine).</summary>
public sealed class DiscordModerationHandler(IAppDbContext db, IDiscordApi discord) : IOutboxHandler
{
    public const string FilterRule = "filter";
    public const string LinksRule = "links";
    public const string GeneralChannel = "general";
    private static readonly IReadOnlyList<string> LinkExemptRoles = ["Moderators", "VIP"];

    public string Type => DiscordModerationService.Type;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var guildId = await DiscordConnectService.ConnectedGuildAsync(db, cancellationToken);
        var s = await db.DiscordModerationSettings.SingleAsync(cancellationToken);
        var log = await db.DiscordNotificationSettings.AsNoTracking().Select(x => x.LogChannelId).SingleAsync(cancellationToken);
        await DiscordConnection.GuardAsync(db, async () =>
        {
            // Keyword presets 1-3: profanity, sexual content, slurs.
            await RuleAsync(guildId, s, FilterRule, s.AutomodFilter, new DiscordAutoModRule("TC Bot: harassment and slurs", 4, [1, 2, 3], [], [], log), cancellationToken);
            var roles = await db.DiscordRoles.AsNoTracking().ToListAsync(cancellationToken);
            var exempt = roles.Where(r => LinkExemptRoles.Any(n => DiscordRefreshService.Plain(n) == DiscordRefreshService.Plain(r.Name)) || r.SyncedWithTwitch).Select(r => r.RoleId).ToList();
            await RuleAsync(guildId, s, LinksRule, s.BlockUnknownLinks, new DiscordAutoModRule("TC Bot: unknown links", 1, [], ["https?://"], exempt, log), cancellationToken);
            var texts = await db.DiscordChannels.AsNoTracking().Where(c => c.Type == DiscordChannelTypes.Text).ToListAsync(cancellationToken);
            var general = texts.FirstOrDefault(c => DiscordRefreshService.Plain(c.Name) == GeneralChannel)?.ChannelId;
            if (general is not null)
            {
                await discord.SetSlowModeAsync(general, s.SlowModeGeneral ? 10 : 0, cancellationToken);
            }

            await discord.SetVerificationLevelAsync(guildId, s.VerificationLevel, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
    }

    private async Task RuleAsync(string guildId, DiscordModerationSettings s, string purpose, bool on, DiscordAutoModRule rule, CancellationToken cancellationToken)
    {
        var existing = s.AutomodRuleIds.GetValueOrDefault(purpose);
        if (on)
        {
            s.SetRuleId(purpose, await discord.SaveAutoModRuleAsync(guildId, existing, rule, cancellationToken));
        }
        else if (existing is not null)
        {
            await discord.DeleteAutoModRuleAsync(guildId, existing, cancellationToken);
            s.SetRuleId(purpose, null);
        }
    }
}
