using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Application.Retention;
using TroubleCouple.Domain.Auditing;
using TroubleCouple.Domain.Community;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Domain.Users;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Retention;

/// <summary>database.md §6: each row just past its limit goes, each row just inside it stays (Phase 11).</summary>
[Collection(DatabaseCollection.Name)]
public sealed class RetentionServiceTests(PostgresFixture db) : IAsyncLifetime
{
    private HubFactory _factory = null!;
    private Guid _user;

    private DateTimeOffset Now => _factory.Clock.GetUtcNow();

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await Db(c => c.Database.ExecuteSqlRawAsync(
            "TRUNCATE stream_viewer_samples, stream_stats, outbox_messages, streams, moderation_queue_items, activity_events, notifications, audit_log, integrations, notification_preferences, user_preferences, user_roles, user_logins, users CASCADE"));
        (await _factory.CreateSignedInClientAsync()).Dispose();
        _user = await Db(c => c.Users.Select(u => u.Id).SingleAsync());
    }

    public Task DisposeAsync() => _factory.DisposeAsync().AsTask();

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task<RetentionResult> Run() => Db(c => new RetentionService(c, _factory.Clock).RunAsync(CancellationToken.None));

    private Task<Guid> Stream(DateTimeOffset startedAt) => Db(async c =>
    {
        var s = Broadcast.FromTwitchBroadcast(Guid.NewGuid().ToString("N"), "Seed", startedAt, TimeSpan.FromMinutes(60), _user);
        c.Streams.Add(s);
        await c.SaveChangesAsync();
        return s.Id;
    });

    [Fact]
    public async Task Viewer_samples_older_than_13_months_are_deleted()
    {
        var stream = await Stream(Now.AddMonths(-14));
        await Db(async c =>
        {
            c.ViewerSamples.Add(ViewerSample.Record(stream, Now.AddMonths(-13).AddMinutes(-1), 10, 0, null));
            c.ViewerSamples.Add(ViewerSample.Record(stream, Now.AddMonths(-12), 10, 0, null));
            return await c.SaveChangesAsync();
        });

        (await Run()).Samples.ShouldBe(1);

        (await Db(c => c.ViewerSamples.Select(v => v.SampledAt).ToListAsync())).ShouldBe([Now.AddMonths(-12)]);
    }

    [Fact]
    public async Task Held_text_is_erased_30_days_after_resolution_and_kept_while_pending()
    {
        await Db(async c =>
        {
            var old = ModerationQueueItem.Hold("old", null, "a", "old text", "spam", Now.AddDays(-40));
            old.Resolve(QueueStatuses.Denied, _user, Now.AddDays(-31));
            var recent = ModerationQueueItem.Hold("recent", null, "b", "recent text", "spam", Now.AddDays(-20));
            recent.Resolve(QueueStatuses.Allowed, _user, Now.AddDays(-29));
            var pending = ModerationQueueItem.Hold("pending", null, "c", "pending text", "spam", Now.AddDays(-60));
            c.ModerationQueueItems.AddRange(old, recent, pending);
            return await c.SaveChangesAsync();
        });

        (await Run()).HeldTexts.ShouldBe(1);

        var texts = await Db(c => c.ModerationQueueItems.ToDictionaryAsync(m => m.ExternalMessageId, m => m.MessageText));
        texts["old"].ShouldBe(string.Empty);
        texts["recent"].ShouldBe("recent text");
        texts["pending"].ShouldBe("pending text");
    }

    [Fact]
    public async Task Activity_and_audit_older_than_24_months_are_deleted()
    {
        await Db(async c =>
        {
            c.ActivityEvents.Add(ActivityEvent.Create("follow", null, "old", null, Now.AddMonths(-24).AddMinutes(-1), "a1"));
            c.ActivityEvents.Add(ActivityEvent.Create("follow", null, "new", null, Now.AddMonths(-23), "a2"));
            c.AuditLog.Add(AuditLogEntry.Record(_user, "old", Now.AddMonths(-24).AddMinutes(-1)));
            c.AuditLog.Add(AuditLogEntry.Record(_user, "new", Now.AddMonths(-23)));
            return await c.SaveChangesAsync();
        });
        var auditBefore = await Db(c => c.AuditLog.CountAsync());

        var result = await Run();

        result.Activity.ShouldBe(1);
        result.Audit.ShouldBe(1);
        (await Db(c => c.ActivityEvents.Select(a => a.ActorName).ToListAsync())).ShouldBe(["new"]);
        (await Db(c => c.AuditLog.CountAsync())).ShouldBe(auditBefore - 1);
        (await Db(c => c.AuditLog.AnyAsync(a => a.Action == "old"))).ShouldBeFalse();
    }

    [Fact]
    public async Task Notifications_older_than_90_days_are_deleted()
    {
        await Db(async c =>
        {
            c.Notifications.Add(Notification.Create(_user, "new_clip", "scissors", "[]", "/", "old", true, Now.AddDays(-91)));
            c.Notifications.Add(Notification.Create(_user, "new_clip", "scissors", "[]", "/", "new", true, Now.AddDays(-89)));
            return await c.SaveChangesAsync();
        });

        (await Run()).Notifications.ShouldBe(1);

        (await Db(c => c.Notifications.Select(n => n.DedupeKey).ToListAsync())).ShouldBe(["new"]);
    }

    [Fact]
    public async Task Streams_deleted_more_than_24_hours_ago_are_removed_and_recent_deletes_stay()
    {
        var old = await Stream(Now.AddDays(-10));
        var recent = await Stream(Now.AddDays(-9));
        var kept = await Stream(Now.AddDays(-8));
        await Db(async c =>
        {
            (await c.Streams.SingleAsync(s => s.Id == old)).Delete(Now.AddHours(-25));
            (await c.Streams.SingleAsync(s => s.Id == recent)).Delete(Now.AddHours(-23));
            return await c.SaveChangesAsync();
        });

        (await Run()).Streams.ShouldBe(1);

        (await Db(c => c.Streams.Select(s => s.Id).ToListAsync())).ShouldBe([recent, kept], ignoreOrder: true);
    }
}
