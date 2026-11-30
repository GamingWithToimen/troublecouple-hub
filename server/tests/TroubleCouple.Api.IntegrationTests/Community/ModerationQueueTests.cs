using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Application.Community;
using TroubleCouple.Domain.Community;
using TroubleCouple.Infrastructure.Persistence;
using TroubleCouple.Infrastructure.Twitch;

namespace TroubleCouple.Api.IntegrationTests.Community;

/// <summary>The AutoMod review queue (D11): Allow and Deny go straight to Twitch, because a hold expires within minutes.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class ModerationQueueTests(PostgresFixture db) : IAsyncLifetime
{
    private const string AutoMod = "POST api.twitch.tv/helix/moderation/automod/message";
    private const string Bans = "POST api.twitch.tv/helix/moderation/bans";
    private HubFactory _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        await CommunitySeed.ResetAsync(_factory);
        _client = await _factory.CreateSignedInClientAsync();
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

    private TwitchEventSubService EventSub => _factory.Services.GetRequiredService<TwitchEventSubService>();

    private static string Notification(string id, string type, string eventJson) =>
        "{\"metadata\":{\"message_id\":\"" + id + "\",\"message_type\":\"notification\",\"message_timestamp\":\"2026-11-28T13:49:00Z\",\"subscription_type\":\"" + type
        + "\"},\"payload\":{\"subscription\":{\"type\":\"" + type + "\"},\"event\":" + eventJson + "}}";

    private static string HoldJson(string msgId = "msg-1", string heldAt = "2026-11-28T13:49:00Z") =>
        $$"""{"broadcaster_user_id":"1000001","user_id":"7","user_login":"toxic_tony99","user_name":"toxic_tony99","message_id":"{{msgId}}","message":{"text":"you are all trash","fragments":[]},"reason":"automod","automod":{"category":"harassment","level":2,"boundaries":[]},"blocked_term":null,"held_at":"{{heldAt}}"}""";

    private Task Hold(string eventSubId = "h1", string msgId = "msg-1", string heldAt = "2026-11-28T13:49:00Z") =>
        EventSub.HandleMessageAsync(Notification(eventSubId, "automod.message.hold", HoldJson(msgId, heldAt)), CancellationToken.None);

    private async Task<JsonElement> Queue()
    {
        using var response = await _client.GetAsync("/api/moderation/queue");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).Clone();
    }

    private async Task<string> ItemId() => (await Queue())[0].GetProperty("id").GetString()!;

    [Fact]
    public async Task A_hold_appears_in_the_queue_once()
    {
        await Hold("h1");
        await Hold("h2"); // redelivered under a new EventSub id, same AutoMod message

        var queue = await Queue();
        queue.GetArrayLength().ShouldBe(1);
        var item = queue[0];
        item.GetProperty("author").GetString().ShouldBe("toxic_tony99");
        item.GetProperty("text").GetString().ShouldBe("you are all trash");
        item.GetProperty("reason").GetString().ShouldBe("Harassment, level 2");
        item.GetProperty("memberId").GetString().ShouldNotBeNull();
    }

    [Fact]
    public async Task Allowing_releases_the_message_on_twitch()
    {
        await Hold();
        _factory.Twitch.On(AutoMod, HttpStatusCode.NoContent, "");

        using var response = await _client.PostAsync($"/api/moderation/queue/{await ItemId()}/allow", null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString().ShouldBe("allowed");
        _factory.Twitch.Calls.Single(c => c.Route == AutoMod).Body.ShouldBe($$"""{"user_id":"{{HubFactory.OwnerTwitchUserId}}","msg_id":"msg-1","action":"ALLOW"}""");
        (await Queue()).GetArrayLength().ShouldBe(0);
        var item = await Db(c => c.ModerationQueueItems.AsNoTracking().SingleAsync());
        item.Status.ShouldBe(QueueStatuses.Allowed);
        item.ResolvedByUserId.ShouldNotBeNull();
    }

    [Fact]
    public async Task Denying_also_times_the_author_out_for_ten_minutes()
    {
        await Hold();
        _factory.Twitch.On(AutoMod, HttpStatusCode.NoContent, "").On(Bans, HttpStatusCode.OK, """{"data":[{}]}""");

        using var response = await _client.PostAsync($"/api/moderation/queue/{await ItemId()}/deny", null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString().ShouldBe("denied");
        _factory.Twitch.Calls.Single(c => c.Route == AutoMod).Body!.ShouldContain("\"action\":\"DENY\"");
        _factory.Twitch.Calls.Single(c => c.Route == Bans).Body.ShouldBe("""{"data":{"user_id":"7","duration":600,"reason":"Held by AutoMod: Harassment, level 2"}}""");
        var action = await Db(c => c.ModerationActions.AsNoTracking().SingleAsync());
        (action.Action, action.DurationSec, action.Result, action.Platform).ShouldBe((ModerationActions.MessageDeny, (int?)600, ModerationResults.Succeeded, ModerationPlatforms.Twitch));
    }

    [Fact]
    public async Task Allowing_twice_calls_twitch_once()
    {
        await Hold();
        _factory.Twitch.On(AutoMod, HttpStatusCode.NoContent, "");
        var id = await ItemId();

        using var first = await _client.PostAsync($"/api/moderation/queue/{id}/allow", null);
        using var second = await _client.PostAsync($"/api/moderation/queue/{id}/allow", null);
        using var deny = await _client.PostAsync($"/api/moderation/queue/{id}/deny", null);

        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await deny.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString().ShouldBe("allowed");
        _factory.Twitch.Calls.Count(c => c.Route == AutoMod).ShouldBe(1);
    }

    [Fact]
    public async Task An_expired_hold_explains_itself()
    {
        await Hold(heldAt: "2026-11-28T13:44:00Z"); // six minutes before the test clock
        var id = await Db(c => c.ModerationQueueItems.Select(i => i.Id).SingleAsync());

        using var response = await _client.PostAsync($"/api/moderation/queue/{id}/allow", null);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString()
            .ShouldBe("This message expired on Twitch. Twitch only holds messages for a few minutes.");
        _factory.Twitch.Calls.ShouldNotContain(c => c.Route == AutoMod);
        (await Queue()).GetArrayLength().ShouldBe(0);
        (await Db(c => c.ModerationQueueItems.AsNoTracking().SingleAsync())).Status.ShouldBe(QueueStatuses.Expired);
    }

    [Fact]
    public async Task Twitch_not_knowing_the_message_expires_it()
    {
        await Hold();
        _factory.Twitch.On(AutoMod, HttpStatusCode.BadRequest, """{"status":400,"message":"invalid msg_id"}""");

        using var response = await _client.PostAsync($"/api/moderation/queue/{await ItemId()}/allow", null);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Db(c => c.ModerationQueueItems.AsNoTracking().SingleAsync())).Status.ShouldBe(QueueStatuses.Expired);
    }

    [Fact]
    public async Task A_decision_made_on_twitch_resolves_the_item()
    {
        await Hold();
        await EventSub.HandleMessageAsync(Notification("u1", "automod.message.update",
            """{"broadcaster_user_id":"1000001","user_id":"7","user_login":"toxic_tony99","user_name":"toxic_tony99","moderator_user_id":"99","moderator_user_login":"modmike","message_id":"msg-1","status":"denied","held_at":"2026-11-28T13:49:00Z"}"""), CancellationToken.None);

        (await Queue()).GetArrayLength().ShouldBe(0);
        var item = await Db(c => c.ModerationQueueItems.AsNoTracking().SingleAsync());
        item.Status.ShouldBe(QueueStatuses.Denied);
        item.ResolvedByUserId.ShouldBeNull();
    }

    [Fact]
    public async Task Text_is_purged_thirty_days_after_resolution()
    {
        await Hold("h1", "old");
        await Hold("h2", "recent");
        await Db(c => c.Database.ExecuteSqlRawAsync(
            "UPDATE moderation_queue_items SET status = 'allowed', resolved_at = CASE external_message_id WHEN 'old' THEN timestamptz '2026-10-01 12:00Z' ELSE timestamptz '2026-11-27 12:00Z' END"));

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ModerationQueueService>().PurgeAsync(CancellationToken.None);
        }

        var items = await Db(c => c.ModerationQueueItems.AsNoTracking().ToDictionaryAsync(i => i.ExternalMessageId, i => i.MessageText));
        items["old"].ShouldBe(string.Empty);
        items["recent"].ShouldBe("you are all trash");
    }

    [Fact]
    public async Task The_queue_count_feeds_the_badge()
    {
        await Hold("h1", "a");
        await Hold("h2", "b");

        using var response = await _client.GetAsync("/api/moderation/queue/count");

        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("count").GetInt32().ShouldBe(2);
    }
}
