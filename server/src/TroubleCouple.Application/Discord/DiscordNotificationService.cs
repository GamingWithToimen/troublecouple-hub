using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Clips;
using TroubleCouple.Application.Common;
using TroubleCouple.Domain.Auditing;
using TroubleCouple.Domain.Clips;
using TroubleCouple.Domain.Common;
using TroubleCouple.Domain.Discord;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Application.Discord;

public sealed record DiscordOptionDto(string Id, string Name);

public sealed record DiscordNotificationsDto(
    bool OnGoLive, bool OnScheduleChange, bool OnClipViews, bool OnRaid, string? GoLiveChannelId, string Mention, string Template, string WelcomeTemplate,
    string? LogChannelId, IReadOnlyList<DiscordOptionDto> Channels, IReadOnlyList<DiscordOptionDto> Roles,
    string? ScheduleChannelId = null, string? ClipChannelId = null, string? WelcomeChannelId = null, string? SessionChannelId = null);

/// <summary>Every channel can be chosen (review I7); the defaults come from the B6 names.</summary>
public sealed record DiscordNotificationsRequest(
    bool OnGoLive, bool OnScheduleChange, bool OnClipViews, bool OnRaid, string? GoLiveChannelId, string? Mention, string? Template, string? WelcomeTemplate,
    string? ScheduleChannelId = null, string? ClipChannelId = null, string? WelcomeChannelId = null, string? LogChannelId = null);

public sealed record DiscordTestRequest(string? Template);

public sealed record DiscordTestResultDto(string Channel);

/// <summary>
/// What TC Bot posts (integrations.md §2.4): stream notifications and their settings, the go-live and raid alerts, the clip
/// feed, the 1,000-view alert and Share to Discord. Everything is queued in the outbox with the change that caused it.
/// Queueing is skipped silently while Discord is not connected.
/// </summary>
public sealed class DiscordNotificationService(IAppDbContext db, IMediaStore media, TimeProvider clock)
{
    public const int ViewsMilestone = 1000;

    public async Task<DiscordNotificationsDto> GetAsync(CancellationToken cancellationToken)
    {
        await DiscordConnectService.ConnectedGuildAsync(db, cancellationToken);
        var s = await db.DiscordNotificationSettings.AsNoTracking().SingleAsync(cancellationToken);
        var channels = await db.DiscordChannels.AsNoTracking()
            .Where(c => c.Type == DiscordChannelTypes.Text || c.Type == DiscordChannelTypes.Announcement)
            .OrderBy(c => c.Position).Select(c => new DiscordOptionDto(c.ChannelId, c.Name)).ToListAsync(cancellationToken);
        var roles = await db.DiscordRoles.AsNoTracking().Where(r => !r.Managed || r.SyncedWithTwitch)
            .OrderByDescending(r => r.Position).Select(r => new DiscordOptionDto(r.RoleId, r.Name)).ToListAsync(cancellationToken);
        return new DiscordNotificationsDto(
            s.OnGoLive, s.OnScheduleChange, s.OnClipViews, s.OnRaid, s.GoLiveChannelId, s.Mention, s.Template, s.WelcomeTemplate, s.LogChannelId, channels, roles,
            s.ScheduleChannelId, s.ClipChannelId, s.WelcomeChannelId, s.SessionChannelId);
    }

    public async Task<DiscordNotificationsDto> SaveAsync(DiscordNotificationsRequest r, Guid userId, CancellationToken cancellationToken)
    {
        await DiscordConnectService.ConnectedGuildAsync(db, cancellationToken);
        foreach (var (field, id) in new[] { ("goLiveChannelId", r.GoLiveChannelId), ("scheduleChannelId", r.ScheduleChannelId), ("clipChannelId", r.ClipChannelId), ("welcomeChannelId", r.WelcomeChannelId), ("logChannelId", r.LogChannelId) })
        {
            if (id is { Length: > 0 } channelId && !await db.DiscordChannels.AnyAsync(c => c.ChannelId == channelId, cancellationToken))
            {
                throw new DomainValidationException(field, "Pick a channel");
            }
        }

        var mention = r.Mention ?? DiscordMention.None;
        if (DiscordMention.Parse(mention) is { Kind: "role", RoleId: { } roleId } && !await db.DiscordRoles.AnyAsync(x => x.RoleId == roleId, cancellationToken))
        {
            throw new DomainValidationException("mention", "Choose a role, @everyone or no mention");
        }

        var settings = await db.DiscordNotificationSettings.SingleAsync(cancellationToken);
        settings.Update(new DiscordNotificationUpdate(
            r.OnGoLive, r.OnScheduleChange, r.OnClipViews, r.OnRaid, r.GoLiveChannelId, mention, r.Template ?? string.Empty, r.WelcomeTemplate ?? string.Empty,
            r.ScheduleChannelId, r.ClipChannelId, r.WelcomeChannelId, r.LogChannelId));
        db.AuditLog.Add(AuditLogEntry.Record(userId, "discord.notifications_changed", clock.GetUtcNow(), "discord_bot"));
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(cancellationToken);
    }

    /// <summary>"Send test": the (unsaved) template with sample values, posted in the bot log channel.</summary>
    public async Task<DiscordTestResultDto> TestAsync(DiscordTestRequest request, CancellationToken cancellationToken)
    {
        await DiscordConnectService.ConnectedGuildAsync(db, cancellationToken);
        var s = await db.DiscordNotificationSettings.AsNoTracking().SingleAsync(cancellationToken);
        var template = DiscordTemplate.Require(request.Template ?? s.Template, DiscordTemplate.Variables, "template");
        var log = s.LogChannelId ?? s.GoLiveChannelId ?? throw new ConflictException("Choose a channel for bot messages first.");
        var channel = await db.DiscordChannels.AsNoTracking().Where(c => c.ChannelId == log).Select(c => c.Name).SingleAsync(cancellationToken);
        var now = clock.GetUtcNow();
        var next = await db.Streams.AsNoTracking().Where(x => x.Status == BroadcastStatuses.Scheduled && x.DeletedAt == null && x.StartsAt > now)
            .OrderBy(x => x.StartsAt).Select(x => new { x.Title, x.CategoryId }).FirstOrDefaultAsync(cancellationToken);
        var game = next?.CategoryId is { } categoryId ? await db.Categories.Where(c => c.Id == categoryId).Select(c => c.Name).SingleOrDefaultAsync(cancellationToken) : null;
        var values = await ValuesAsync(next?.Title ?? "Test stream", game ?? "Just Chatting", s.Mention, cancellationToken);
        // The test never pings: its mention renders but allowed_mentions is empty.
        db.OutboxMessages.Add(DiscordPosts.Message(log, DiscordTemplate.Render(template, values), DiscordMention.None, null, now));
        await db.SaveChangesAsync(cancellationToken);
        return new DiscordTestResultDto("#" + channel);
    }

    /// <summary>Go-live alert, once per broadcast (review focus 5).</summary>
    public async Task QueueGoLiveAsync(Broadcast stream, string? gameName, CancellationToken cancellationToken)
    {
        if (!await ConnectedAsync(cancellationToken))
        {
            return;
        }

        var s = await db.DiscordNotificationSettings.AsNoTracking().SingleAsync(cancellationToken);
        var on = await db.DiscordBotModules.AsNoTracking().Select(m => m.GoLiveAlerts).SingleAsync(cancellationToken);
        if (!s.OnGoLive || !on || !stream.PostDiscordAlert)
        {
            return;
        }

        if (await db.OutboxMessages.AnyAsync(m => m.Type == DiscordPosts.Type && m.AggregateType == GoLiveAggregate && m.AggregateId == stream.Id, cancellationToken))
        {
            return;
        }

        var now = clock.GetUtcNow();
        if (s.GoLiveChannelId is null)
        {
            db.AuditLog.Add(AuditLogEntry.Record(null, "discord.alert_skipped", now, "stream", stream.Id.ToString(), JsonSerializer.Serialize(new { reason = "No go-live channel is set" })));
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        var game = gameName ?? (stream.CategoryId is { } c ? await db.Categories.Where(x => x.Id == c).Select(x => x.Name).SingleOrDefaultAsync(cancellationToken) : null) ?? "Just Chatting";
        var values = await ValuesAsync(stream.Title, game, s.Mention, cancellationToken);
        var login = await LoginAsync(cancellationToken);
        // The start time busts Discord's image cache, so the preview is this stream's and not an old one.
        var started = (stream.ActualStartedAt ?? now).ToUnixTimeSeconds();
        var embed = new DiscordEmbed(stream.Title, $"Playing {game}", values["link"], $"https://static-cdn.jtvnw.net/previews-ttv/live_user_{login}-1280x720.jpg?t={started}");
        db.OutboxMessages.Add(DiscordPosts.Message(s.GoLiveChannelId, Fit(DiscordTemplate.Render(s.Template, values)), s.Mention, embed, now, GoLiveAggregate, stream.Id));
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>"When we raid another channel" (outgoing channel.raid).</summary>
    public async Task QueueRaidAsync(string toName, string toLogin, int viewers, CancellationToken cancellationToken)
    {
        if (!await ConnectedAsync(cancellationToken))
        {
            return;
        }

        var s = await db.DiscordNotificationSettings.AsNoTracking().SingleAsync(cancellationToken);
        if (!s.OnRaid || s.GoLiveChannelId is null)
        {
            return;
        }

        var embed = new DiscordEmbed($"We're raiding {toName} with {viewers.ToString("N0", CultureInfo.InvariantCulture)} viewers 💜", "Follow us over and say hi!", $"https://twitch.tv/{toLogin}", null);
        db.OutboxMessages.Add(DiscordPosts.Message(s.GoLiveChannelId, string.Empty, DiscordMention.None, embed, clock.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Clip feed: the first time the team publishes a clip. Not saved here: the caller saves with its own change.</summary>
    public async Task QueueClipFeedAsync(Clip clip, CancellationToken cancellationToken)
    {
        if (clip.DiscordPostedAt is not null || !await ConnectedAsync(cancellationToken))
        {
            return;
        }

        var channel = await db.DiscordNotificationSettings.AsNoTracking().Select(s => s.ClipChannelId).SingleAsync(cancellationToken);
        var on = await db.DiscordBotModules.AsNoTracking().Select(m => m.ClipFeed).SingleAsync(cancellationToken);
        if (!on || channel is null || (clip.Kind == ClipKinds.Upload && !await FitsAsync(clip, cancellationToken)))
        {
            return;
        }

        clip.MarkPostedToDiscord(clock.GetUtcNow());
        db.OutboxMessages.Add(ClipPost(channel, clip, string.Empty));
    }

    /// <summary>
    /// "When a clip gets 1,000 views": once per clip, and only for clips the team published while Discord is connected.
    /// The milestone is marked either way, so connecting later or publishing later never floods the channel (review C1).
    /// Not saved here.
    /// </summary>
    public async Task QueueMilestoneAsync(Clip clip, CancellationToken cancellationToken)
    {
        if (clip.ViewCount < ViewsMilestone || clip.ViewsMilestoneNotifiedAt is not null)
        {
            return;
        }

        clip.MarkMilestoneNotified(clock.GetUtcNow());
        if (clip.HubStatus != ClipStatuses.Published || !await ConnectedAsync(cancellationToken))
        {
            return;
        }

        var s = await db.DiscordNotificationSettings.AsNoTracking().SingleAsync(cancellationToken);
        if (!s.OnClipViews || s.ClipChannelId is null)
        {
            return;
        }

        db.OutboxMessages.Add(DiscordPosts.Message(
            s.ClipChannelId, $"🎉 **{clip.Title}** by {clip.CreatorName} just passed 1,000 views!", DiscordMention.None, Embed(clip), clock.GetUtcNow()));
    }

    /// <summary>"Share to Discord" (POST /api/clips/{id}/share): posts any clip on demand, drafts too.</summary>
    public async Task<string> ShareAsync(Guid clipId, Guid userId, CancellationToken cancellationToken)
    {
        await DiscordConnectService.ConnectedGuildAsync(db, cancellationToken);
        var clip = await db.Clips.SingleOrDefaultAsync(c => c.Id == clipId, cancellationToken) ?? throw new NotFoundException("Clip not found");
        var channelId = await db.DiscordNotificationSettings.AsNoTracking().Select(s => s.ClipChannelId).SingleAsync(cancellationToken)
            ?? throw new ConflictException("Choose a clip channel on the Discord page first.");
        if (clip.Kind == ClipKinds.Upload)
        {
            var limit = await db.DiscordGuilds.AsNoTracking().Select(g => g.BoostTier).FirstAsync(cancellationToken);
            var bytes = new DiscordGuild { BoostTier = limit }.UploadLimitBytes;
            if (media.PathOf(clip.Id) is not { } path)
            {
                throw new ConflictException("The file of this upload is missing.");
            }

            if (new FileInfo(path).Length > bytes)
            {
                throw new ConflictException($"This file is larger than Discord allows for the server ({bytes / (1024 * 1024)} MB). Share a shorter clip.");
            }
        }

        var now = clock.GetUtcNow();
        clip.MarkPostedToDiscord(now);
        db.OutboxMessages.Add(ClipPost(channelId, clip, string.Empty));
        db.AuditLog.Add(AuditLogEntry.Record(userId, "discord.clip_shared", now, "clip", clip.Id.ToString()));
        await db.SaveChangesAsync(cancellationToken);
        return "#" + await db.DiscordChannels.AsNoTracking().Where(c => c.ChannelId == channelId).Select(c => c.Name).SingleOrDefaultAsync(cancellationToken);
    }

    private const string GoLiveAggregate = "discord.golive";

    /// <summary>A rendered post longer than Discord's 2,000 characters is cut with an ellipsis instead of being refused.</summary>
    public static string Fit(string text) => text.Length <= DiscordTemplate.MaxLength ? text : string.Concat(text.AsSpan(0, DiscordTemplate.MaxLength - 1), "…");

    private Domain.Outbox.OutboxMessage ClipPost(string channelId, Clip clip, string content) =>
        DiscordPosts.Message(channelId, content, DiscordMention.None, Embed(clip), clock.GetUtcNow(), "clip", clip.Id, clip.Kind == ClipKinds.Upload ? clip.Id : null);

    private static DiscordEmbed Embed(Clip clip) => new(
        clip.Title,
        clip.Kind switch
        {
            ClipKinds.Highlight => $"Exported by {clip.CreatorName}",
            ClipKinds.Upload => $"Uploaded by {clip.CreatorName}",
            _ => $"Clipped by {clip.CreatorName}",
        },
        clip.Kind == ClipKinds.Upload ? null : clip.Url,
        string.IsNullOrEmpty(clip.ThumbnailUrl) ? null : clip.ThumbnailUrl);

    private async Task<bool> FitsAsync(Clip clip, CancellationToken cancellationToken)
    {
        var tier = await db.DiscordGuilds.AsNoTracking().Select(g => g.BoostTier).FirstOrDefaultAsync(cancellationToken);
        return media.PathOf(clip.Id) is { } path && new FileInfo(path).Length <= new DiscordGuild { BoostTier = tier }.UploadLimitBytes;
    }

    private Task<bool> ConnectedAsync(CancellationToken cancellationToken) =>
        db.Integrations.AnyAsync(i => i.Provider == Providers.Discord && i.State == IntegrationStates.Connected, cancellationToken);

    private async Task<string> LoginAsync(CancellationToken cancellationToken) =>
        await db.Workspaces.AsNoTracking().Select(w => w.TwitchChannelLogin).FirstAsync(cancellationToken);

    private async Task<Dictionary<string, string>> ValuesAsync(string title, string game, string mention, CancellationToken cancellationToken)
    {
        var workspace = await db.Workspaces.AsNoTracking().Select(w => new { w.Name, w.TwitchChannelLogin }).FirstAsync(cancellationToken);
        return new Dictionary<string, string>
        {
            ["streamer"] = workspace.Name,
            ["title"] = title,
            ["game"] = game,
            ["role"] = DiscordMention.Parse(mention).Text,
            ["link"] = $"https://twitch.tv/{workspace.TwitchChannelLogin}",
        };
    }
}
