using Discord;
using Discord.WebSocket;
using Microsoft.Extensions.Logging;
using TroubleCouple.Application.Abstractions;

namespace TroubleCouple.Integrations.Discord;

/// <summary>
/// TC Bot's gateway connection through Discord.Net (ADR-013): only the gateway, REST stays in <see cref="DiscordApi"/>.
/// Intents per integrations.md §2.3; never the presence intent.
/// </summary>
public sealed partial class DiscordGateway(TimeProvider clock, ILogger<DiscordGateway> logger) : IDiscordGateway, IAsyncDisposable
{
    public const GatewayIntents Intents =
        GatewayIntents.Guilds | GatewayIntents.GuildMembers | GatewayIntents.GuildMessages | GatewayIntents.MessageContent |
        GatewayIntents.GuildVoiceStates | GatewayIntents.GuildScheduledEvents | GatewayIntents.AutoModerationActionExecution;

    private DiscordSocketClient? _client;
    private ulong _guildId;
    private DateTimeOffset? _connectedSince;

    public event Func<DiscordGatewayEvent, Task>? Received;

    public DiscordBotStatus Status
    {
        get
        {
            var c = _client;
            var state = c?.ConnectionState switch
            {
                ConnectionState.Connected => "online",
                ConnectionState.Connecting => "connecting",
                _ => "offline",
            };
            var user = c?.CurrentUser;
            var name = user is null ? null : user.Discriminator is "0" or "0000" ? user.Username : $"{user.Username}#{user.Discriminator}";
            return new DiscordBotStatus(state, name, DiscordConfig.Version, state == "online" ? _connectedSince : null, state == "online" ? c!.Latency : null);
        }
    }

    public IReadOnlyDictionary<string, int>? RoleMemberCounts
    {
        get
        {
            var guild = _client?.GetGuild(_guildId);
            return guild is null || !guild.HasAllMembers
                ? null
                : guild.Roles.ToDictionary(r => r.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), r => r.Members.Count());
        }
    }

    public bool? CanReadHistory(string channelId)
    {
        var guild = _client?.GetGuild(_guildId);
        if (guild?.CurrentUser is not { } me || !ulong.TryParse(channelId, System.Globalization.CultureInfo.InvariantCulture, out var id) || guild.GetChannel(id) is not { } channel)
        {
            return null;
        }

        var permissions = me.GetPermissions(channel);
        return permissions.ViewChannel && permissions.ReadMessageHistory;
    }

    public async Task StartAsync(string botToken, string guildId, CancellationToken cancellationToken)
    {
        await StopAsync(cancellationToken);
        _guildId = ulong.Parse(guildId, System.Globalization.CultureInfo.InvariantCulture);
        var client = new DiscordSocketClient(new DiscordSocketConfig { GatewayIntents = Intents, AlwaysDownloadUsers = true, LogLevel = LogSeverity.Info });
        client.Log += OnLogAsync;
        client.Connected += () =>
        {
            _connectedSince = clock.GetUtcNow();
            return Task.CompletedTask;
        };
        client.MessageReceived += m => m.Channel is SocketGuildChannel gc ? RaiseAsync(new MessageSeen(
            Id(m.Channel.Id), Id(m.Id), Id(m.Author.Id), (m.Author as SocketGuildUser)?.DisplayName ?? m.Author.Username, m.Author.IsBot,
            m.Author is SocketGuildUser g ? [.. g.Roles.Select(r => Id(r.Id))] : [], m.Content, m.Timestamp)
        { GuildId = Id(gc.Guild.Id) }) : Task.CompletedTask;
        client.UserJoined += u => RaiseAsync(new MemberJoined(Id(u.Id), u.DisplayName, clock.GetUtcNow()) { GuildId = Id(u.Guild.Id), Username = u.Username });
        client.ButtonExecuted += c => c.GuildId is { } guildOfButton
            ? RaiseAsync(new ButtonPressed(
                Id(c.Id), c.Token, c.Data.CustomId, Id(c.User.Id), c.User.Username,
                c.User is SocketGuildUser member ? [.. member.Roles.Select(r => Id(r.Id))] : [], clock.GetUtcNow())
            { GuildId = Id(guildOfButton) })
            : Task.CompletedTask;
        client.UserLeft += (guild, u) => RaiseAsync(new MemberLeft(Id(u.Id), clock.GetUtcNow()) { GuildId = Id(guild.Id) });
        client.UserVoiceStateUpdated += async (_, before, after) =>
        {
            foreach (var channel in new[] { before.VoiceChannel, after.VoiceChannel }.OfType<SocketVoiceChannel>().DistinctBy(c => c.Id))
            {
                await RaiseAsync(new VoiceCountChanged(Id(channel.Id), channel.ConnectedUsers.Count, clock.GetUtcNow()) { GuildId = Id(channel.Guild.Id) });
            }
        };
        client.AutoModActionExecuted += (guild, action, _) => action.Type == AutoModActionType.BlockMessage
            ? RaiseAsync(new AutoModBlocked(clock.GetUtcNow()) { GuildId = Id(guild.Id) })
            : Task.CompletedTask;
        _client = client;
        await client.LoginAsync(TokenType.Bot, botToken);
        await client.StartAsync();
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_client is not { } client)
        {
            return;
        }

        _client = null;
        _connectedSince = null;
        await client.StopAsync();
        await client.LogoutAsync();
        await client.DisposeAsync();
    }

    public async ValueTask DisposeAsync() => await StopAsync(CancellationToken.None);

    private static string Id(ulong id) => id.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Events go through one bounded queue with a single reader: the gateway never waits for the database, and a raid or
    /// chat burst cannot start hundreds of database calls at once. When the queue is full the oldest event is dropped.
    /// </summary>
    private readonly System.Threading.Channels.Channel<DiscordGatewayEvent> _queue =
        System.Threading.Channels.Channel.CreateBounded<DiscordGatewayEvent>(new System.Threading.Channels.BoundedChannelOptions(2000)
        {
            FullMode = System.Threading.Channels.BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        });

    private Task? _reader;

    private Task RaiseAsync(DiscordGatewayEvent e)
    {
        _reader ??= Task.Run(ReadAsync);
        _queue.Writer.TryWrite(e);
        return Task.CompletedTask;
    }

    private async Task ReadAsync()
    {
        await foreach (var e in _queue.Reader.ReadAllAsync())
        {
            if (Received is { } handler)
            {
                try
                {
                    await handler(e);
                }
                catch (Exception error)
                {
                    LogHandlerFailed(error);
                }
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Handling a Discord event failed")]
    private partial void LogHandlerFailed(Exception error);

    private Task OnLogAsync(LogMessage message)
    {
        var level = message.Severity switch
        {
            LogSeverity.Critical => LogLevel.Critical,
            LogSeverity.Error => LogLevel.Error,
            LogSeverity.Warning => LogLevel.Warning,
            LogSeverity.Info => LogLevel.Information,
            _ => LogLevel.Debug,
        };
        LogGateway(level, message.Exception, message.Source, message.Message);
        return Task.CompletedTask;
    }

    [LoggerMessage(Message = "Discord {Source}: {Text}")]
    private partial void LogGateway(LogLevel level, Exception? error, string source, string? text);
}
