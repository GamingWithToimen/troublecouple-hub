using System.Threading.Channels;
using TroubleCouple.Application.Abstractions;

namespace TroubleCouple.Integrations.Discord;

/// <summary>
/// Gateway events go through a bounded queue with a single reader: the gateway never waits for the database, and a raid or
/// chat burst cannot start hundreds of database calls at once. When the queue is full the oldest event is dropped.
/// Button clicks have their own queue and reader (review M3): Discord needs their answer within 3 seconds, so a click never
/// waits behind chat messages and is never dropped to make room for them.
/// </summary>
public sealed class GatewayEventQueue : IAsyncDisposable
{
    private readonly Func<DiscordGatewayEvent, Task> _handle;
    private readonly Action<Exception> _failed;
    private readonly Channel<DiscordGatewayEvent> _events =
        Channel.CreateBounded<DiscordGatewayEvent>(new BoundedChannelOptions(2000) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    private readonly Channel<DiscordGatewayEvent> _buttons = Channel.CreateUnbounded<DiscordGatewayEvent>(new UnboundedChannelOptions { SingleReader = true });
    private readonly Task _reader;
    private readonly Task _buttonReader;

    public GatewayEventQueue(Func<DiscordGatewayEvent, Task> handle, Action<Exception> failed)
    {
        _handle = handle;
        _failed = failed;
        _reader = Task.Run(() => ReadAsync(_events.Reader));
        _buttonReader = Task.Run(() => ReadAsync(_buttons.Reader));
    }

    public void Raise(DiscordGatewayEvent e) => (e is ButtonPressed ? _buttons : _events).Writer.TryWrite(e);

    private async Task ReadAsync(ChannelReader<DiscordGatewayEvent> reader)
    {
        await foreach (var e in reader.ReadAllAsync())
        {
            try
            {
                await _handle(e);
            }
            catch (Exception error)
            {
                _failed(error);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _events.Writer.TryComplete();
        _buttons.Writer.TryComplete();
        await Task.WhenAll(_reader, _buttonReader);
    }
}
