using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Api.IntegrationTests.Community;
using TroubleCouple.Application.Notifications;
using TroubleCouple.Domain.Community;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Domain.Outbox;
using TroubleCouple.Infrastructure.Outbox;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Notifications;

/// <summary>D33: Discord DMs to the chosen server members. The test clock starts at 14:50 Amsterdam time.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class NotificationDmTests(PostgresFixture db) : IAsyncLifetime
{
    private const string OpenDm = "POST discord.com/api/v10/users/@me/channels";
    private const string DmPost = "POST discord.com/api/v10/channels/dm1/messages";
    private const string Preferences = "/api/me/notification-preferences";
    private HubFactory _factory = null!;
    private HttpClient _client = null!;

    private DateTimeOffset Now => _factory.Clock.GetUtcNow();

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        await CommunitySeed.ResetAsync(_factory, discord: true);
        await Db(async c =>
        {
            c.CommunityMembers.AddRange(
                CommunityMember.FromDiscord("501", "tijme", Now, Now), CommunityMember.FromDiscord("502", "partner", Now, Now), CommunityMember.FromDiscord("503", "third", Now, Now));
            return await c.SaveChangesAsync();
        });
        _client = await _factory.CreateSignedInClientAsync();
        _factory.Twitch.On(OpenDm, HttpStatusCode.OK, """{"id":"dm1"}""").On(DmPost, HttpStatusCode.OK, """{"id":"m1"}""");
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<HttpResponseMessage> Choose(params string[] ids)
    {
        var current = await _client.GetFromJsonAsync<JsonElement>(Preferences);
        return await _client.PutAsJsonAsync(Preferences, new { events = current.GetProperty("events"), quietHoursEnabled = true, dmRecipientIds = ids });
    }

    private Task Raise(string type = "new_subscriber", string name = "Viewer_9", string? key = null) => Db(async c =>
    {
        await NotificationService.RaiseAsync(c, Now, new NotificationDraft(type, "star", [new(name, true), new(" subscribed", false)], "/community", key), CancellationToken.None);
        return await c.SaveChangesAsync();
    });

    private Task<int> RunOutbox() => _factory.Services.GetRequiredService<OutboxProcessor>().RunOnceAsync(CancellationToken.None);

    private Task<List<OutboxMessage>> Dms() => Db(c => c.OutboxMessages.AsNoTracking().Where(m => m.Type == NotificationDm.Type).ToListAsync());

    private string[] Sent() =>
        [.. _factory.Twitch.Calls.Where(c => c.Route == DmPost).Select(c => JsonDocument.Parse(c.Body!).RootElement.GetProperty("content").GetString()!)];

    [Fact]
    public async Task Dm_goes_to_each_recipient()
    {
        (await Choose("501", "502")).StatusCode.ShouldBe(HttpStatusCode.OK);

        await Raise();
        await RunOutbox();

        _factory.Twitch.Calls.Where(c => c.Route == OpenDm).Select(c => JsonDocument.Parse(c.Body!).RootElement.GetProperty("recipient_id").GetString()).Order().ShouldBe(["501", "502"]);
        Sent().ShouldBe(["**Viewer\\_9** subscribed", "**Viewer\\_9** subscribed"]);
    }

    [Fact]
    public async Task The_chosen_recipients_are_shown_and_candidates_can_be_searched()
    {
        await Choose("502");

        var recipients = (await _client.GetFromJsonAsync<JsonElement>(Preferences)).GetProperty("dmRecipients");
        recipients.GetArrayLength().ShouldBe(1);
        recipients[0].GetProperty("discordUserId").GetString().ShouldBe("502");
        recipients[0].GetProperty("name").GetString().ShouldBe("partner");

        var found = await _client.GetFromJsonAsync<JsonElement>("/api/me/dm-candidates?q=TIJ");
        found.EnumerateArray().Select(m => m.GetProperty("name").GetString()).ShouldBe(["tijme"]);
    }

    [Fact]
    public async Task Saving_without_recipients_in_the_request_keeps_them()
    {
        await Choose("501");
        var current = await _client.GetFromJsonAsync<JsonElement>(Preferences);
        await _client.PutAsJsonAsync(Preferences, new { events = current.GetProperty("events"), quietHoursEnabled = true });
        (await _client.GetFromJsonAsync<JsonElement>(Preferences)).GetProperty("dmRecipients").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task No_recipients_no_dm()
    {
        await Raise();
        (await Dms()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Dm_cell_off_no_dm_and_only_dm_still_dedupes()
    {
        await Choose("501");
        await Raise("new_follower");
        (await Dms()).ShouldBeEmpty();

        await Db(c => c.Database.ExecuteSqlRawAsync("UPDATE notification_preferences SET enabled = (channel = 'discord_dm') WHERE event_type = 'new_follower'"));
        await Raise("new_follower", key: "k");
        await Raise("new_follower", key: "k");
        (await Dms()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Discord_not_connected_no_dm()
    {
        await Choose("501");
        await Db(c => c.Integrations.Where(i => i.Provider == Providers.Discord).ExecuteUpdateAsync(s => s.SetProperty(i => i.State, IntegrationStates.Disconnected)));
        await Raise();
        (await Dms()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Dm_in_quiet_hours_is_dropped()
    {
        await Choose("501");
        _factory.Clock.SetUtcNow(new DateTimeOffset(2026, 11, 29, 0, 0, 0, TimeSpan.Zero)); // 01:00 in Amsterdam
        await Raise();
        (await Dms()).ShouldBeEmpty();
        (await Db(c => c.Notifications.CountAsync(n => n.InApp))).ShouldBe(1);
    }

    [Fact]
    public async Task A_dm_that_is_retried_into_quiet_hours_is_dropped()
    {
        await Choose("501");
        await Raise();
        _factory.Clock.SetUtcNow(new DateTimeOffset(2026, 11, 29, 0, 30, 0, TimeSpan.Zero));
        await RunOutbox();
        Sent().ShouldBeEmpty();
        (await Dms()).Single().Status.ShouldBe(OutboxStatuses.Succeeded);
    }

    [Fact]
    public async Task Attention_in_quiet_hours_waits_until_the_end()
    {
        await Choose("501");
        _factory.Clock.SetUtcNow(new DateTimeOffset(2026, 11, 29, 0, 30, 0, TimeSpan.Zero));
        await Raise("integration_attention");
        await RunOutbox();
        Sent().ShouldBeEmpty();

        (await Dms()).Single().NextAttemptAt.ShouldBe(new DateTimeOffset(2026, 11, 29, 8, 0, 0, TimeSpan.Zero)); // 09:00 in Amsterdam
        _factory.Clock.SetUtcNow(new DateTimeOffset(2026, 11, 29, 8, 0, 0, TimeSpan.Zero));
        await RunOutbox();
        Sent().Length.ShouldBe(1);
    }

    [Fact]
    public async Task Attention_retried_into_quiet_hours_also_waits()
    {
        await Choose("501");
        await Raise("integration_attention");
        _factory.Clock.SetUtcNow(new DateTimeOffset(2026, 11, 29, 0, 30, 0, TimeSpan.Zero));
        await RunOutbox();
        Sent().ShouldBeEmpty();

        (await Dms()).Single().ShouldSatisfyAllConditions(
            m => m.Status.ShouldBe(OutboxStatuses.Pending), m => m.Attempts.ShouldBe(0), m => m.NextAttemptAt.ShouldBe(new DateTimeOffset(2026, 11, 29, 8, 0, 0, TimeSpan.Zero)));
        _factory.Clock.SetUtcNow(new DateTimeOffset(2026, 11, 29, 8, 0, 0, TimeSpan.Zero));
        await RunOutbox();
        Sent().Length.ShouldBe(1);
    }

    [Fact]
    public async Task A_stream_reminder_is_not_sent_after_the_stream_started()
    {
        await Choose("501");
        await Db(async c =>
        {
            var category = TroubleCouple.Domain.Streams.Category.Create("33", "Phasmophobia", "", Now);
            c.Categories.Add(category);
            c.Streams.Add(TroubleCouple.Domain.Streams.Broadcast.Create(
                new("Ghost night", category.Id, Now.AddMinutes(30), 120, null, [], false), "scheduled", await c.Users.Select(u => u.Id).SingleAsync(), Now));
            return await c.SaveChangesAsync();
        });
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<NotificationJobService>().RunAsync(CancellationToken.None);
        }

        (await Dms()).Count.ShouldBe(1);
        _factory.Clock.Advance(TimeSpan.FromMinutes(31));
        await RunOutbox();
        Sent().ShouldBeEmpty();
    }

    [Fact]
    public async Task Sixth_follow_in_ten_minutes_sends_no_dm()
    {
        await Choose("501", "502");
        for (var i = 0; i < 6; i++)
        {
            await Raise(name: $"v{i}");
        }

        (await Dms()).Count.ShouldBe(10);
        (await Db(c => c.Notifications.CountAsync())).ShouldBe(6);
        await Raise("stream_starts_soon");
        (await Dms()).Count.ShouldBe(12);
        _factory.Clock.Advance(TimeSpan.FromMinutes(10));
        await Raise();
        (await Dms()).Count.ShouldBe(14);
    }

    [Fact]
    public async Task Closed_dms_fail_once_without_retry()
    {
        await Choose("501");
        await Raise();
        await RunOutbox(); // uses the stub's queued success
        _factory.Twitch.On(DmPost, HttpStatusCode.Forbidden, """{"code":50007,"message":"Cannot send messages to this user"}""");
        await Raise();
        await RunOutbox();
        (await Dms()).OrderBy(m => m.Id).Select(m => (m.Status, m.Attempts)).ShouldBe([(OutboxStatuses.Succeeded, 1), (OutboxStatuses.Failed, 1)]);
    }

    [Fact]
    public async Task A_removed_recipient_gets_no_queued_dm()
    {
        await Choose("501");
        await Raise();
        await Choose();
        await RunOutbox();
        Sent().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("999")]
    [InlineData("501", "502", "503")]
    public async Task Recipient_outside_the_server_or_more_than_two_is_400(params string[] ids)
    {
        var response = await Choose(ids);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("dmRecipientIds", out _).ShouldBeTrue();
    }
}
