using TroubleCouple.Application.Abstractions;

namespace TroubleCouple.Api.IntegrationTests.Discord;

/// <summary>Stands in for the Discord.Net gateway: tests raise events by hand.</summary>
public sealed class FakeDiscordGateway : IDiscordGateway
{
    public string? StartedWith { get; private set; }

    public int Starts { get; private set; }

    public int Stops { get; private set; }

    public DiscordBotStatus Status => StartedWith is null
        ? new DiscordBotStatus("offline", null, "test", null, null)
        : new DiscordBotStatus("online", "TC Bot#4822", "test", new DateTimeOffset(2026, 11, 10, 12, 0, 0, TimeSpan.Zero), 42);

    public IReadOnlyDictionary<string, int>? RoleMemberCounts { get; set; }

    public event Func<DiscordGatewayEvent, Task>? Received;

    public Task StartAsync(string botToken, string guildId, CancellationToken cancellationToken)
    {
        StartedWith = botToken;
        Starts++;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        StartedWith = null;
        Stops++;
        return Task.CompletedTask;
    }

    public Task RaiseAsync(DiscordGatewayEvent e) => Received?.Invoke(e) ?? Task.CompletedTask;
}
