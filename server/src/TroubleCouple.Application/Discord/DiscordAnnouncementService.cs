using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Auditing;
using TroubleCouple.Domain.Common;
using TroubleCouple.Domain.Discord;
using TroubleCouple.Domain.Outbox;

namespace TroubleCouple.Application.Discord;

public sealed record DiscordAnnouncementRequest(string? ChannelId, string? Mention, string? Message, bool? ConfirmEveryone);

public sealed record DiscordAnnouncementDto(Guid Id, string Status, string Channel);

/// <summary>"Post a Discord announcement": saved, then posted as an embed by the outbox (api.md §9).</summary>
public sealed class DiscordAnnouncementService(IAppDbContext db, TimeProvider clock)
{
    public const string Type = "discord.announcement.post";

    public async Task<DiscordAnnouncementDto> PostAsync(DiscordAnnouncementRequest r, Guid userId, string? idempotencyKey, CancellationToken cancellationToken)
    {
        await DiscordConnectService.ConnectedGuildAsync(db, cancellationToken);
        if (idempotencyKey is { Length: > 0 } key)
        {
            var earlier = await db.DiscordAnnouncements.AsNoTracking().SingleOrDefaultAsync(a => a.PostedByUserId == userId && a.IdempotencyKey == key.Trim(), cancellationToken);
            if (earlier is not null)
            {
                return await ToDtoAsync(earlier, cancellationToken);
            }
        }

        var channel = await db.DiscordChannels.AsNoTracking()
            .SingleOrDefaultAsync(c => c.ChannelId == r.ChannelId && (c.Type == DiscordChannelTypes.Text || c.Type == DiscordChannelTypes.Announcement), cancellationToken)
            ?? throw new DomainValidationException("channelId", "Pick a channel");
        var mention = DiscordMention.Parse(r.Mention ?? DiscordMention.None);
        if (mention.Kind == DiscordMention.Everyone && r.ConfirmEveryone != true)
        {
            throw new DomainValidationException("confirmEveryone", "Confirm that you want to notify everyone in the server.");
        }

        var now = clock.GetUtcNow();
        var announcement = DiscordAnnouncement.Create(channel.ChannelId, mention.Value, r.Message ?? string.Empty, userId, now, idempotencyKey);
        db.DiscordAnnouncements.Add(announcement);
        db.OutboxMessages.Add(OutboxMessage.Create(Type, "discord_announcement", announcement.Id, "{}", now));
        db.AuditLog.Add(AuditLogEntry.Record(userId, "discord.announcement_posted", now, "discord_channel", channel.ChannelId));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException) when (announcement.IdempotencyKey is { } sameKey)
        {
            // A simultaneous request with the same key won: answer with its announcement.
            var winner = await db.DiscordAnnouncements.AsNoTracking().SingleAsync(a => a.PostedByUserId == userId && a.IdempotencyKey == sameKey, cancellationToken);
            return await ToDtoAsync(winner, cancellationToken);
        }

        return new DiscordAnnouncementDto(announcement.Id, announcement.Status, "#" + channel.Name);
    }

    private async Task<DiscordAnnouncementDto> ToDtoAsync(DiscordAnnouncement a, CancellationToken cancellationToken) =>
        new(a.Id, a.Status, "#" + await db.DiscordChannels.AsNoTracking().Where(c => c.ChannelId == a.ChannelId).Select(c => c.Name).SingleOrDefaultAsync(cancellationToken));
}

public sealed class DiscordAnnouncementHandler(IAppDbContext db, IDiscordApi discord, TimeProvider clock) : IOutboxHandler
{
    public string Type => DiscordAnnouncementService.Type;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var a = await db.DiscordAnnouncements.SingleAsync(x => x.Id == message.AggregateId, cancellationToken);
        if (a.Status == DiscordAnnouncementStatuses.Posted)
        {
            return;
        }

        var mention = DiscordMention.Parse(a.Mention);
        var outgoing = new DiscordOutgoingMessage(mention.Text, new DiscordEmbed(null, a.Message, null, null), mention, Nonce: DiscordConnection.Nonce(a.Id));
        var id = await DiscordConnection.GuardAsync(db, discord, () => discord.PostMessageAsync(a.ChannelId, outgoing, cancellationToken), cancellationToken);
        a.MarkPosted(id, clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The team sees it in "View logs"; in-app notifications arrive with the notifications phase.</summary>
    public async Task OnFailedAsync(OutboxMessage message, string error, CancellationToken cancellationToken)
    {
        var a = await db.DiscordAnnouncements.SingleAsync(x => x.Id == message.AggregateId, cancellationToken);
        a.MarkFailed(error);
        db.AuditLog.Add(AuditLogEntry.Record(null, "discord.announcement_failed", clock.GetUtcNow(), "discord_announcement", a.Id.ToString(), JsonSerializer.Serialize(new { error })));
        await db.SaveChangesAsync(cancellationToken);
    }
}
