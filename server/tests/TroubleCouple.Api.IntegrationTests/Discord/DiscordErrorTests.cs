using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Application.Discord;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Domain.Outbox;
using TroubleCouple.Infrastructure.Outbox;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Discord;

/// <summary>Review focus 1 and 2: Discord refuses or slows down a post.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class DiscordErrorTests(PostgresFixture db) : IAsyncLifetime
{
    private const string Post = "POST discord.com/api/v10/channels/" + DiscordSeed.LiveNow + "/messages";
    private HubFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await DiscordSeed.ResetAsync(_factory);
        (await _factory.CreateSignedInClientAsync()).Dispose();
        await DiscordSeed.ConnectAsync(_factory);
        await Db(async c =>
        {
            c.OutboxMessages.Add(DiscordPosts.Message(DiscordSeed.LiveNow, "We are live!", "none", null, _factory.Clock.GetUtcNow()));
            return await c.SaveChangesAsync();
        });
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task<int> Run() => _factory.Services.GetRequiredService<OutboxProcessor>().RunOnceAsync(CancellationToken.None);

    private Task<OutboxMessage> Message() => Db(c => c.OutboxMessages.AsNoTracking().SingleAsync());

    [Fact]
    public async Task A_rate_limited_post_is_retried_not_duplicated()
    {
        _factory.Twitch.On(Post, HttpStatusCode.TooManyRequests, """{"message":"You are being rate limited.","retry_after":1.5}""")
            .On(Post, HttpStatusCode.OK, """{"id":"9001"}""");

        await Run();
        var waiting = await Message();
        waiting.Status.ShouldBe(OutboxStatuses.Pending);
        waiting.Attempts.ShouldBe(0);
        waiting.NextAttemptAt.ShouldBe(_factory.Clock.GetUtcNow().AddSeconds(1.5));

        await Run(); // too early: nothing is sent
        _factory.Clock.Advance(TimeSpan.FromSeconds(2));
        await Run();

        (await Message()).Status.ShouldBe(OutboxStatuses.Succeeded);
        _factory.Twitch.Calls.Count(c => c.Route == Post).ShouldBe(2);
    }

    [Fact]
    public async Task Unauthorized_marks_the_integration_as_error()
    {
        _factory.Twitch.On(Post, HttpStatusCode.Unauthorized, """{"message":"401: Unauthorized","code":0}""");

        await Run();

        (await Message()).Status.ShouldBe(OutboxStatuses.Failed);
        var discord = await Db(c => c.Integrations.AsNoTracking().SingleAsync(i => i.Provider == Providers.Discord));
        discord.State.ShouldBe(IntegrationStates.Error);
        discord.LastErrorMessage.ShouldBe("TC Bot lost access to the server. Reconnect Discord in Settings.");
    }

    [Fact]
    public async Task A_refused_post_is_not_retried()
    {
        _factory.Twitch.On(Post, HttpStatusCode.BadRequest, """{"message":"Invalid Form Body","code":50035}""");

        await Run();

        var message = await Message();
        message.Status.ShouldBe(OutboxStatuses.Failed);
        message.LastError.ShouldBe("Discord refused the request: Invalid Form Body");
    }
}
