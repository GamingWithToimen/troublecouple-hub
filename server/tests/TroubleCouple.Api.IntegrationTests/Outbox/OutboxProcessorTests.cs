using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Application.Integrations;
using TroubleCouple.Application.Streams;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Domain.Outbox;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Infrastructure.Outbox;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Outbox;

[Collection(DatabaseCollection.Name)]
public sealed class OutboxProcessorTests(PostgresFixture db) : IAsyncLifetime
{
    private const string Segment = "POST api.twitch.tv/helix/schedule/segment";
    private const string Patch = "PATCH api.twitch.tv/helix/schedule/segment";
    private const string Delete = "DELETE api.twitch.tv/helix/schedule/segment";
    private HubFactory _factory = null!;
    private Guid _streamId;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await Db(c => c.Database.ExecuteSqlRawAsync(
            "TRUNCATE outbox_messages, streams, categories, audit_log, integrations, notification_preferences, user_preferences, user_roles, user_logins, users CASCADE"));
        (await _factory.CreateSignedInClientAsync()).Dispose();

        _streamId = await Db(async c =>
        {
            var now = _factory.Clock.GetUtcNow();
            var category = Category.Create("1234", "Lethal Company", "https://example.test/box.jpg", now);
            c.Categories.Add(category);
            var details = new BroadcastDetails("Lethal Company with chat", category.Id, now.AddDays(2), 180, "", ["English"], true);
            var stream = Broadcast.Create(details, BroadcastStatuses.Scheduled, await c.Users.Select(u => u.Id).SingleAsync(), now);
            c.Streams.Add(stream);
            c.OutboxMessages.Add(TwitchSchedule.Upsert(stream.Id, now));
            await c.SaveChangesAsync();
            return stream.Id;
        });
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task<int> Run() => _factory.Services.GetRequiredService<OutboxProcessor>().RunOnceAsync(CancellationToken.None);

    private Task<Broadcast> Stream() => Db(c => c.Streams.AsNoTracking().SingleAsync(s => s.Id == _streamId));

    private Task<List<OutboxMessage>> Messages() => Db(c => c.OutboxMessages.AsNoTracking().OrderBy(m => m.CreatedAt).ToListAsync());

    [Fact]
    public async Task Upsert_without_segment_id_creates_and_stores_the_id()
    {
        _factory.Twitch.On(Segment, HttpStatusCode.OK, """{"data":{"segments":[{"id":"seg-1"}]}}""");

        (await Run()).ShouldBe(1);

        var stream = await Stream();
        stream.TwitchSegmentId.ShouldBe("seg-1");
        stream.SyncStatus.ShouldBe(SyncStatuses.Synced);
        (await Messages()).ShouldHaveSingleItem().Status.ShouldBe(OutboxStatuses.Succeeded);
        var body = JsonDocument.Parse(_factory.Twitch.Calls.Single(c => c.Route == Segment).Body!).RootElement;
        body.GetProperty("category_id").GetString().ShouldBe("1234");
        body.GetProperty("title").GetString().ShouldBe("Lethal Company with chat");
    }

    [Fact]
    public async Task Upsert_with_segment_id_updates()
    {
        await Db(async c =>
        {
            (await c.Streams.SingleAsync()).SetSegment("seg-9");
            return await c.SaveChangesAsync();
        });
        _factory.Twitch.On(Patch, HttpStatusCode.OK, """{"data":{"segments":[{"id":"seg-9"}]}}""");

        await Run();

        _factory.Twitch.Calls.ShouldHaveSingleItem().Query.ShouldContain("id=seg-9");
        (await Stream()).SyncStatus.ShouldBe(SyncStatuses.Synced);
    }

    [Fact]
    public async Task A_twitch_outage_keeps_the_change_and_retries_later()
    {
        _factory.Twitch.On(Segment, HttpStatusCode.ServiceUnavailable, """{"message":"Service Unavailable"}""");

        await Run();

        var message = (await Messages()).ShouldHaveSingleItem();
        message.Status.ShouldBe(OutboxStatuses.Pending);
        message.Attempts.ShouldBe(1);
        message.NextAttemptAt.ShouldBe(_factory.Clock.GetUtcNow().AddMinutes(1));
        (await Stream()).SyncStatus.ShouldBe(SyncStatuses.Pending);

        // Not due yet: nothing happens. After a minute Twitch is back and the change arrives.
        (await Run()).ShouldBe(0);
        _factory.Clock.Advance(TimeSpan.FromMinutes(1));
        _factory.Twitch.On(Segment, HttpStatusCode.OK, """{"data":{"segments":[{"id":"seg-1"}]}}""");
        (await Run()).ShouldBe(1);
        (await Stream()).SyncStatus.ShouldBe(SyncStatuses.Synced);
    }

    [Fact]
    public async Task Client_errors_fail_immediately_without_backoff()
    {
        _factory.Twitch.On(Segment, HttpStatusCode.BadRequest, """{"status":400,"message":"Invalid category_id"}""");

        await Run();

        (await Messages()).ShouldHaveSingleItem().Status.ShouldBe(OutboxStatuses.Failed);
        var stream = await Stream();
        stream.SyncStatus.ShouldBe(SyncStatuses.Failed);
        stream.SyncError.ShouldBe("Invalid category_id");
    }

    [Fact]
    public async Task Delete_waits_seven_seconds_for_undo()
    {
        await Db(async c =>
        {
            await c.OutboxMessages.ExecuteDeleteAsync();
            var stream = await c.Streams.SingleAsync();
            stream.SetSegment("seg-1");
            stream.Delete(_factory.Clock.GetUtcNow());
            c.OutboxMessages.Add(TwitchSchedule.Delete(_streamId, "seg-1", _factory.Clock.GetUtcNow()));
            return await c.SaveChangesAsync();
        });
        _factory.Twitch.On(Delete, HttpStatusCode.NoContent);

        (await Run()).ShouldBe(0);
        _factory.Clock.Advance(TimeSpan.FromSeconds(7));
        (await Run()).ShouldBe(1);

        _factory.Twitch.Calls.ShouldHaveSingleItem().Query.ShouldContain("id=seg-1");
        (await Stream()).TwitchSegmentId.ShouldBeNull();
    }

    [Fact]
    public async Task A_stream_restored_within_the_undo_window_stays_on_twitch()
    {
        await Db(async c =>
        {
            await c.OutboxMessages.ExecuteDeleteAsync();
            var stream = await c.Streams.SingleAsync();
            stream.SetSegment("seg-1");
            c.OutboxMessages.Add(TwitchSchedule.Delete(_streamId, "seg-1", _factory.Clock.GetUtcNow()));
            return await c.SaveChangesAsync(); // deleted_at stays null: the Undo already happened
        });
        _factory.Clock.Advance(TimeSpan.FromSeconds(7));

        await Run();

        _factory.Twitch.Calls.ShouldBeEmpty();
        (await Stream()).TwitchSegmentId.ShouldBe("seg-1");
    }

    [Fact]
    public async Task Two_processors_never_send_the_same_message()
    {
        _factory.Twitch.On(Segment, HttpStatusCode.OK, """{"data":{"segments":[{"id":"seg-1"}]}}""");

        var results = await Task.WhenAll(Run(), Run(), Run());

        results.Sum().ShouldBe(1);
        _factory.Twitch.Calls.Count(c => c.Route == Segment).ShouldBe(1);
    }

    [Fact]
    public async Task Revocation_after_disconnect_clears_the_tokens()
    {
        await Db(async c =>
        {
            await c.OutboxMessages.ExecuteDeleteAsync();
            (await c.Integrations.SingleAsync(i => i.Provider == Providers.Twitch)).Disconnect();
            c.OutboxMessages.Add(TwitchConnection.Revoke(_factory.Clock.GetUtcNow()));
            return await c.SaveChangesAsync();
        });
        _factory.Clock.Advance(TimeSpan.FromSeconds(7));
        _factory.Twitch.On("POST id.twitch.tv/oauth2/revoke", HttpStatusCode.OK);

        await Run();

        _factory.Twitch.Calls.ShouldHaveSingleItem().Body.ShouldBe("client_id=test-client-id&token=real-access-token");
        (await Db(c => c.Integrations.AsNoTracking().SingleAsync(i => i.Provider == Providers.Twitch))).AccessTokenProtected.ShouldBeNull();
    }
}
