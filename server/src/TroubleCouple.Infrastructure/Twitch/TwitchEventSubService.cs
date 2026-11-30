using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Live;

namespace TroubleCouple.Infrastructure.Twitch;

/// <summary>
/// Keeps the EventSub WebSocket open (integrations.md §1.3, ADR-012): subscribes on welcome, follows
/// session_reconnect, reconnects when keepalives stop, and reconciles after every new session.
/// Each message is handled by <see cref="HandleMessageAsync"/>, which tests call directly.
/// </summary>
public sealed partial class TwitchEventSubService(
    IServiceScopeFactory scopes, LiveTracker tracker, Application.Community.CommunityChatCounter chat, IConfiguration configuration, TimeProvider clock,
    ILogger<TwitchEventSubService> logger) : BackgroundService
{
    private static readonly Uri DefaultUrl = new("wss://eventsub.wss.twitch.tv/ws");
    private Uri? _reconnectUrl;
    private bool _transferred;

    /// <summary>From the welcome message: no message for longer than this (plus margin) means the socket is dead.</summary>
    public TimeSpan KeepaliveTimeout { get; private set; } = TimeSpan.FromSeconds(10);

    public async Task HandleMessageAsync(string json, CancellationToken cancellationToken)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var metadata = root.GetProperty("metadata");
        var type = metadata.GetProperty("message_type").GetString();
        var payload = root.GetProperty("payload");

        switch (type)
        {
            case "session_welcome":
                var session = payload.GetProperty("session");
                if (session.TryGetProperty("keepalive_timeout_seconds", out var keepalive) && keepalive.ValueKind == JsonValueKind.Number)
                {
                    KeepaliveTimeout = TimeSpan.FromSeconds(keepalive.GetInt32());
                }

                await using (var scope = scopes.CreateAsyncScope())
                {
                    // After session_reconnect the subscriptions move to the new session by themselves.
                    if (!_transferred)
                    {
                        await SubscribeAsync(scope.ServiceProvider, session.GetProperty("id").GetString()!, cancellationToken);
                    }

                    _transferred = false;
                    await scope.ServiceProvider.GetRequiredService<LiveStreamService>().ReconcileAsync(cancellationToken);
                }

                break;
            case "session_reconnect":
                _reconnectUrl = new Uri(payload.GetProperty("session").GetProperty("reconnect_url").GetString()!);
                _transferred = true;
                break;
            case "revocation":
                LogRevoked(payload.GetProperty("subscription").GetProperty("type").GetString() ?? "?");
                break;
            case "notification":
                if (tracker.FirstTime(metadata.GetProperty("message_id").GetString()!, clock.GetUtcNow()))
                {
                    await DispatchAsync(metadata.GetProperty("subscription_type").GetString(), payload.GetProperty("event"), metadata.GetProperty("message_id").GetString()!, cancellationToken);
                }

                break;
        }
    }

    private async Task DispatchAsync(string? subscription, JsonElement e, string messageId, CancellationToken cancellationToken)
    {
        switch (subscription)
        {
            case "channel.chat.message":
                // Counted only, per chatter for the member list; the text is never stored (D17).
                tracker.AddChatMessage();
                chat.Add(Text(e, "chatter_user_id"), Text(e, "chatter_user_login"), Text(e, "chatter_user_name"), clock.GetUtcNow());
                return;
            case "channel.follow":
                tracker.AddFollow();
                break;
        }

        await using var scope = scopes.CreateAsyncScope();
        // Community and AutoMod events are handled on their own: one bad event (a missing field, a database error) is
        // logged and skipped, because an exception here would drop the socket and every event until the reconnect.
        try
        {
            switch (subscription)
            {
                case "automod.message.hold":
                    await scope.ServiceProvider.GetRequiredService<Application.Community.ModerationQueueService>().HoldAsync(e, cancellationToken);
                    return;
                case "automod.message.update":
                    await scope.ServiceProvider.GetRequiredService<Application.Community.ModerationQueueService>().UpdateAsync(e, cancellationToken);
                    return;
            }

            if (subscription is not null && Application.Community.CommunityEventIngest.Types.Contains(subscription)
                && await scope.ServiceProvider.GetRequiredService<Application.Community.CommunityEventIngest>().HandleAsync(subscription, e, messageId, cancellationToken))
            {
                return;
            }
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            LogCommunityEventFailed(error, subscription, messageId);
            return;
        }

        var live = scope.ServiceProvider.GetRequiredService<LiveStreamService>();
        switch (subscription)
        {
            case "stream.online":
                await live.OnlineAsync(e.GetProperty("id").GetString()!, e.GetProperty("started_at").GetDateTimeOffset(), cancellationToken);
                break;
            case "stream.offline":
                await live.OfflineAsync(cancellationToken);
                break;
            case "channel.update":
                await live.ChannelUpdatedAsync(Text(e, "title"), Text(e, "category_id"), Text(e, "category_name"), cancellationToken);
                break;
            case "channel.raid":
                // Outgoing raids only (the subscription's condition is from_broadcaster_user_id).
                await scope.ServiceProvider.GetRequiredService<Application.Discord.DiscordNotificationService>().QueueRaidAsync(
                    Text(e, "to_broadcaster_user_name") ?? "a friend", Text(e, "to_broadcaster_user_login") ?? string.Empty,
                    e.TryGetProperty("viewers", out var viewers) ? viewers.GetInt32() : 0, cancellationToken);
                break;
        }
    }

    private static string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static async Task SubscribeAsync(IServiceProvider services, string sessionId, CancellationToken cancellationToken)
    {
        var twitch = services.GetRequiredService<ITwitchApi>();
        var broadcaster = (await services.GetRequiredService<ITwitchTokens>().GetAsync(cancellationToken)).BroadcasterId;
        var self = new Dictionary<string, string> { ["broadcaster_user_id"] = broadcaster };
        (string Type, string Version, Dictionary<string, string> Condition)[] subscriptions =
        [
            ("stream.online", "1", self),
            ("stream.offline", "1", self),
            ("channel.update", "2", self),
            ("channel.follow", "2", new() { ["broadcaster_user_id"] = broadcaster, ["moderator_user_id"] = broadcaster }),
            ("channel.chat.message", "1", new() { ["broadcaster_user_id"] = broadcaster, ["user_id"] = broadcaster }),
            ("channel.raid", "1", new() { ["from_broadcaster_user_id"] = broadcaster }),

            // Community and moderation (Phase 8).
            ("channel.raid", "1", new() { ["to_broadcaster_user_id"] = broadcaster }),
            ("channel.subscribe", "1", self),
            ("channel.subscription.message", "1", self),
            ("channel.subscription.gift", "1", self),
            ("channel.vip.add", "1", self),
            ("channel.vip.remove", "1", self),
            ("channel.moderator.add", "1", self),
            ("channel.moderator.remove", "1", self),
            ("automod.message.hold", "2", new() { ["broadcaster_user_id"] = broadcaster, ["moderator_user_id"] = broadcaster }),
            ("automod.message.update", "2", new() { ["broadcaster_user_id"] = broadcaster, ["moderator_user_id"] = broadcaster }),
        ];
        foreach (var (type, version, condition) in subscriptions)
        {
            await twitch.CreateEventSubSubscriptionAsync(type, version, condition, sessionId, cancellationToken);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Jobs:Enabled", true))
        {
            return;
        }

        var url = configuration["Twitch:EventSubUrl"] is { Length: > 0 } configured ? new Uri(configured) : DefaultUrl;
        var failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await TwitchConnectedAsync(stoppingToken))
                {
                    await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
                    continue;
                }

                using var socket = new ClientWebSocket();
                await socket.ConnectAsync(_reconnectUrl ?? url, stoppingToken);
                _reconnectUrl = null;
                failures = 0;
                while (socket.State == WebSocketState.Open && _reconnectUrl is null)
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                    timeout.CancelAfter(KeepaliveTimeout + TimeSpan.FromSeconds(10));
                    var message = await ReceiveAsync(socket, timeout.Token);
                    if (message is null)
                    {
                        break;
                    }

                    await HandleMessageAsync(message, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                // Keepalive timeout, network error, Twitch error: start a fresh session after a short, growing pause.
                _reconnectUrl = null;
                _transferred = false;
                failures++;
                LogDisconnected(e);
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(60, 2 * failures)), stoppingToken);
            }
        }
    }

    private async Task<bool> TwitchConnectedAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        try
        {
            await scope.ServiceProvider.GetRequiredService<ITwitchTokens>().GetAsync(cancellationToken);
            return true;
        }
        catch (TwitchNotConnectedException)
        {
            return false;
        }
    }

    private static async Task<string?> ReceiveAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[16 * 1024];
        using var text = new MemoryStream();
        while (true)
        {
            var result = await socket.ReceiveAsync(buffer, cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            text.Write(buffer, 0, result.Count);
            if (result.EndOfMessage)
            {
                return Encoding.UTF8.GetString(text.ToArray());
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "EventSub connection lost; reconnecting")]
    private partial void LogDisconnected(Exception error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Skipped EventSub {Type} message {MessageId}: handling it failed")]
    private partial void LogCommunityEventFailed(Exception error, string? type, string messageId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Twitch revoked the EventSub subscription {Type}")]
    private partial void LogRevoked(string type);
}
