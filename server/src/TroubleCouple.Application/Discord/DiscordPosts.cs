using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Clips;
using TroubleCouple.Domain.Clips;
using TroubleCouple.Domain.Discord;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Domain.Outbox;

namespace TroubleCouple.Application.Discord;

/// <summary>What a <c>discord.message.post</c> outbox message carries. <see cref="AttachClipId"/> attaches an uploaded clip's file (D31).</summary>
public sealed record DiscordPostPayload(string ChannelId, string Content, string Mention, DiscordEmbed? Embed, Guid? AttachClipId = null);

public static class DiscordPosts
{
    public const string Type = "discord.message.post";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static OutboxMessage Message(string channelId, string content, string mention, DiscordEmbed? embed, DateTimeOffset now, string? aggregateType = null, Guid? aggregateId = null, Guid? attachClipId = null) =>
        OutboxMessage.Create(Type, aggregateType, aggregateId, JsonSerializer.Serialize(new DiscordPostPayload(channelId, content, mention, embed, attachClipId), Json), now);

    public static DiscordPostPayload Read(OutboxMessage message) =>
        JsonSerializer.Deserialize<DiscordPostPayload>(message.Payload, Json) ?? throw new InvalidOperationException("Empty Discord post");

    public static T ReadAs<T>(OutboxMessage message) =>
        JsonSerializer.Deserialize<T>(message.Payload, Json) ?? throw new InvalidOperationException("Empty outbox payload");

    public static string Write<T>(T payload) => JsonSerializer.Serialize(payload, Json);
}

/// <summary>
/// Shared by every Discord call that writes: a 401 / 403 "Missing Access" turns the integration amber only when the
/// server itself is out of reach. Discord answers 50001 for one channel the bot cannot see too; that is a channel
/// problem with its own sentence, and the bot keeps running (review I1).
/// </summary>
public static class DiscordConnection
{
    public const string ChannelHidden = "TC Bot cannot see this channel. Give TC Bot access to it in Discord, or pick another channel.";

    public static async Task<T> GuardAsync<T>(IAppDbContext db, IDiscordApi discord, Func<Task<T>> work, CancellationToken cancellationToken)
    {
        try
        {
            return await work();
        }
        catch (DiscordNotConnectedException e)
        {
            var integration = await db.Integrations.SingleOrDefaultAsync(i => i.Provider == Providers.Discord, cancellationToken);
            if (integration?.ExternalAccountId is { } guildId && await ReachableAsync(discord, guildId, cancellationToken))
            {
                throw new DiscordApiException(403, ChannelHidden);
            }

            if (integration is { State: IntegrationStates.Connected })
            {
                integration.MarkError("bot_access_lost", e.Message);
                await db.SaveChangesAsync(cancellationToken);
            }

            throw;
        }
    }

    public static Task GuardAsync(IAppDbContext db, IDiscordApi discord, Func<Task> work, CancellationToken cancellationToken) =>
        GuardAsync(db, discord, async () =>
        {
            await work();
            return true;
        }, cancellationToken);

    private static async Task<bool> ReachableAsync(IDiscordApi discord, string guildId, CancellationToken cancellationToken)
    {
        try
        {
            await discord.GetGuildAsync(guildId, cancellationToken);
            return true;
        }
        catch (Exception e) when (e is DiscordNotConnectedException or DiscordApiException)
        {
            // Only a server that answers counts as reachable.
            return false;
        }
    }

    /// <summary>A Discord nonce (at most 25 characters) from an outbox message id: a retry after a lost answer is not posted twice.</summary>
    public static string Nonce(Guid id) => Convert.ToBase64String(id.ToByteArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>Posts one bot message (go-live, raid, clip feed, share, test, welcome) in the outbox (ADR-003).</summary>
public sealed class DiscordPostHandler(IAppDbContext db, IDiscordApi discord, IMediaStore media) : IOutboxHandler
{
    public string Type => DiscordPosts.Type;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var post = DiscordPosts.Read(message);
        DiscordAttachment? file = null;
        if (post.AttachClipId is { } clipId && media.PathOf(clipId) is { } path)
        {
            var title = await db.Clips.Where(c => c.Id == clipId && c.Kind == ClipKinds.Upload).Select(c => c.Title).SingleOrDefaultAsync(cancellationToken) ?? "clip";
            file = new DiscordAttachment(SafeFileName(title) + ".mp4", () => File.OpenRead(path));
        }

        var outgoing = new DiscordOutgoingMessage(post.Content, post.Embed, DiscordMention.Parse(post.Mention), file, DiscordConnection.Nonce(message.Id));
        await DiscordConnection.GuardAsync(db, discord, () => discord.PostMessageAsync(post.ChannelId, outgoing, cancellationToken), cancellationToken);
    }

    private static string SafeFileName(string title)
    {
        var name = new string([.. title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)]).Trim();
        return name.Length == 0 ? "clip" : name[..Math.Min(name.Length, 80)];
    }
}
