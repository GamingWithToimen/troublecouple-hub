using Shouldly;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Integrations.Discord;

namespace TroubleCouple.Integrations.Tests.Discord;

/// <summary>Review M3: a button click must be answered within Discord's 3 seconds, even during a chat burst.</summary>
public sealed class GatewayEventQueueTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 20, 0, 0, TimeSpan.Zero);

    private static MessageSeen Message(int i) => new("c1", $"m{i}", "u1", "chatter", false, [], "hi", At);

    [Fact]
    public async Task A_button_click_does_not_wait_behind_a_chat_burst()
    {
        var clicked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var messagesHandled = 0;
        await using var queue = new GatewayEventQueue(async e =>
        {
            if (e is ButtonPressed)
            {
                clicked.TrySetResult();
                return;
            }

            await Task.Delay(20); // a slow database write per chat message
            Interlocked.Increment(ref messagesHandled);
        }, _ => { });

        for (var i = 0; i < 500; i++)
        {
            queue.Raise(Message(i)); // 500 × 20 ms = 10 s of chat work
        }

        queue.Raise(new ButtonPressed("i1", "tok", "session:x:join", "u2", "player", [], At));

        (await Task.WhenAny(clicked.Task, Task.Delay(TimeSpan.FromSeconds(2)))).ShouldBe(clicked.Task);
        Volatile.Read(ref messagesHandled).ShouldBeLessThan(500);
    }

    [Fact]
    public async Task A_failing_handler_is_reported_and_the_queue_keeps_going()
    {
        var seen = new List<string>();
        var failures = 0;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var queue = new GatewayEventQueue(e =>
        {
            var id = ((MessageSeen)e).MessageId;
            lock (seen)
            {
                seen.Add(id);
            }

            if (id == "m2")
            {
                done.TrySetResult();
            }

            return id == "m1" ? throw new InvalidOperationException("boom") : Task.CompletedTask;
        }, _ => Interlocked.Increment(ref failures));

        queue.Raise(Message(0));
        queue.Raise(Message(1));
        queue.Raise(Message(2));

        await done.Task.WaitAsync(TimeSpan.FromSeconds(2));
        seen.ShouldBe(["m0", "m1", "m2"]);
        failures.ShouldBe(1);
    }
}
