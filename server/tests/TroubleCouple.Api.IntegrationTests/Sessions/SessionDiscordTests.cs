using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Api.IntegrationTests.Community;
using TroubleCouple.Api.IntegrationTests.Discord;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Discord;
using TroubleCouple.Application.Sessions;
using TroubleCouple.Domain.Community;
using TroubleCouple.Domain.Outbox;
using TroubleCouple.Domain.Sessions;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Infrastructure.Outbox;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Sessions;

/// <summary>Community members join from the Discord post (D15); the waitlist promotes with a DM; a reminder 30 minutes before.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class SessionDiscordTests(PostgresFixture db) : IAsyncLifetime
{
    private const string Callback = "POST discord.com/api/v10/interactions/i1/tok/callback";
    private const string Post = "POST discord.com/api/v10/channels/" + DiscordSeed.General + "/messages";
    private const string OpenDm = "POST discord.com/api/v10/users/@me/channels";
    private const string DmPost = "POST discord.com/api/v10/channels/dm1/messages";
    private HubFactory _factory = null!;
    private HttpClient _client = null!;
    private Guid _game;

    private DateTimeOffset Now => _factory.Clock.GetUtcNow();

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        await CommunitySeed.ResetAsync(_factory, discord: true);
        _game = await Db(async c =>
        {
            var category = Category.Create("511224", "Lethal Company", "https://example.test/lc.jpg", Now);
            c.Categories.Add(category);
            (await c.DiscordNotificationSettings.SingleAsync()).FillChannels(null, null, null, null, null, DiscordSeed.General);
            await c.SaveChangesAsync();
            return category.Id;
        });
        _client = await _factory.CreateSignedInClientAsync();
        _factory.Twitch.On(Callback, HttpStatusCode.NoContent, "");
        _factory.Twitch.On(Post, HttpStatusCode.OK, """{"id":"msg1"}""");
        _factory.Twitch.On("PATCH discord.com/api/v10/channels/" + DiscordSeed.General + "/messages/msg1", HttpStatusCode.OK, "{}");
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

    private Task<int> RunOutbox() => _factory.Services.GetRequiredService<OutboxProcessor>().RunOnceAsync(CancellationToken.None);

    private async Task<Guid> Create(int max = 4, string audience = "everyone", string date = "2026-12-05", string time = "21:00", bool addMe = false)
    {
        using var response = await _client.PostAsJsonAsync("/api/sessions", new
        {
            categoryId = _game,
            title = "Viewer crew #13",
            date,
            time,
            platform = "pc",
            maxPlayers = max,
            voiceChannelId = (string?)null,
            audience,
            notes = (string?)null,
            addMe,
        });
        response.EnsureSuccessStatusCode();
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await RunOutbox();
        return id;
    }

    private async Task Press(Guid session, string action, string userId = "555", string name = "nightowl", params string[] roles)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DiscordEventHandler>().HandleAsync(
            new ButtonPressed("i1", "tok", $"session:{session}:{action}", userId, name, roles, Now) { GuildId = DiscordSeed.GuildId }, CancellationToken.None);
    }

    private string LastAnswer() =>
        JsonDocument.Parse(_factory.Twitch.Calls.Last(c => c.Route == Callback).Body!).RootElement.GetProperty("data").GetProperty("content").GetString()!;

    private Task<List<SessionParticipant>> Players(Guid session) => Db(c => c.SessionParticipants.AsNoTracking().Where(p => p.SessionId == session).ToListAsync());

    [Fact]
    public async Task A_join_button_adds_the_member_and_answers_ephemerally()
    {
        var id = await Create();

        await Press(id, "join");

        LastAnswer().ShouldBe("You're in. See you at 21:00!");
        var member = await Db(c => c.CommunityMembers.AsNoTracking().SingleAsync(m => m.DiscordUserId == "555"));
        member.DiscordUsername.ShouldBe("nightowl");
        (await Players(id)).Single().ShouldSatisfyAllConditions(
            p => p.MemberId.ShouldBe(member.Id), p => p.Source.ShouldBe(ParticipantSources.Discord), p => p.Status.ShouldBe(ParticipantStatuses.Joined));
        (await Db(c => c.OutboxMessages.AsNoTracking().CountAsync(m => m.Type == DiscordSessionPost.Type && m.Status == OutboxStatuses.Pending))).ShouldBe(1);

        await Press(id, "leave");
        LastAnswer().ShouldBe("You left the session.");
        await Press(id, "leave");
        LastAnswer().ShouldBe("You weren't in this session.");
    }

    [Fact]
    public async Task Audience_is_enforced_from_discord_roles_and_double_clicks_are_idempotent()
    {
        var subs = await Create(audience: "subscribers");
        await Press(subs, "join");
        LastAnswer().ShouldBe("This session is for subscribers.");
        (await Players(subs)).ShouldBeEmpty();

        await Press(subs, "join", roles: DiscordSeed.TwitchSubscriber);
        LastAnswer().ShouldBe("You're in. See you at 21:00!");
        await Press(subs, "join", roles: DiscordSeed.TwitchSubscriber);
        LastAnswer().ShouldBe("You're already in.");
        (await Players(subs)).Count.ShouldBe(1);

        var mods = await Create(audience: "vips_and_mods");
        await Press(mods, "join", "556", "viewer", DiscordSeed.TwitchSubscriber);
        LastAnswer().ShouldBe("This session is for VIPs and mods.");
        await Press(mods, "join", "556", "viewer", DiscordSeed.Moderators);
        LastAnswer().ShouldBe("You're in. See you at 21:00!");
    }

    [Fact]
    public async Task A_full_session_waitlists_with_the_number()
    {
        var id = await Create(max: 2);
        await Press(id, "join", "1", "a");
        await Press(id, "join", "2", "b");

        await Press(id, "join", "3", "c");
        LastAnswer().ShouldBe("Added to the waitlist, number 1. We'll DM you if a slot opens.");
        await Press(id, "join", "3", "c");
        LastAnswer().ShouldBe("You're already on the waitlist, number 1.");
    }

    [Fact]
    public async Task Buttons_on_a_cancelled_or_started_session_answer_and_change_nothing()
    {
        var cancelled = await Create();
        (await _client.PostAsync($"/api/sessions/{cancelled}/cancel", null)).EnsureSuccessStatusCode();
        await Press(cancelled, "join");
        LastAnswer().ShouldBe("This session was cancelled.");

        var started = await Create(date: "2026-11-28", time: "15:00");
        _factory.Clock.Advance(TimeSpan.FromMinutes(15));
        await Press(started, "join");
        LastAnswer().ShouldBe("This session already started.");
        (await Players(started)).ShouldBeEmpty();
        (await Players(cancelled)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_promotion_queues_one_dm_and_a_post_edit()
    {
        var id = await Create(max: 2);
        await Press(id, "join", "1", "a");
        await Press(id, "join", "2", "b");
        await Press(id, "join", "3", "waiting_wendy");
        await RunOutbox();
        _factory.Twitch.On(OpenDm, HttpStatusCode.OK, """{"id":"dm1"}""").On(DmPost, HttpStatusCode.OK, """{"id":"x"}""");

        await Press(id, "leave", "1", "a");
        await RunOutbox();

        (await Players(id)).Count(p => p.Status == ParticipantStatuses.Joined).ShouldBe(2);
        _factory.Twitch.Calls.Single(c => c.Route == OpenDm).Body.ShouldBe("""{"recipient_id":"3"}""");
        JsonDocument.Parse(_factory.Twitch.Calls.Single(c => c.Route == DmPost).Body!).RootElement.GetProperty("content").GetString()
            .ShouldBe("A slot opened in **Viewer crew #13** (Sat 5 Dec at 21:00). You're in!");
        await Press(id, "leave", "1", "a");
        await RunOutbox();
        _factory.Twitch.Calls.Count(c => c.Route == OpenDm).ShouldBe(1);
    }

    [Fact]
    public async Task An_unexpected_failure_still_gets_an_answer()
    {
        // Review M4: anything other than a domain refusal must still answer the click, not leave "This interaction failed".
        var id = await Create();
        // A database failure while the player is stored (a DbUpdateException, as the review describes).
        await Db(c => c.Database.ExecuteSqlRawAsync("""
            CREATE OR REPLACE FUNCTION tc_test_refuse() RETURNS trigger AS $$ BEGIN RAISE EXCEPTION 'refused for the test'; END $$ LANGUAGE plpgsql;
            CREATE TRIGGER tc_test_refuse BEFORE INSERT ON session_participants FOR EACH ROW EXECUTE FUNCTION tc_test_refuse();
            """));
        try
        {
            await Press(id, "join");
        }
        finally
        {
            await Db(c => c.Database.ExecuteSqlRawAsync("DROP TRIGGER tc_test_refuse ON session_participants; DROP FUNCTION tc_test_refuse();"));
        }

        LastAnswer().ShouldBe("Something went wrong. Try again in a moment.");
    }

    [Fact]
    public async Task Leave_from_someone_who_never_joined_stores_nobody()
    {
        // Review M5.
        var id = await Create();

        await Press(id, "leave", "999", "passerby");

        LastAnswer().ShouldBe("You weren't in this session.");
        (await Db(c => c.CommunityMembers.AsNoTracking().AnyAsync(m => m.DiscordUserId == "999"))).ShouldBeFalse();
    }

    [Fact]
    public async Task A_promotion_dm_is_skipped_when_the_player_left_before_it_was_sent()
    {
        // Review M6: promoted, then left again before the outbox ran.
        var id = await Create(max: 2);
        await Press(id, "join", "1", "a");
        await Press(id, "join", "2", "b");
        await Press(id, "join", "3", "waiting_wendy");
        await RunOutbox();
        _factory.Twitch.On(OpenDm, HttpStatusCode.OK, """{"id":"dm1"}""").On(DmPost, HttpStatusCode.OK, """{"id":"x"}""");

        await Press(id, "leave", "1", "a");
        await Press(id, "leave", "3", "waiting_wendy");
        await RunOutbox();

        _factory.Twitch.Calls.ShouldNotContain(c => c.Route == OpenDm);
    }

    [Fact]
    public async Task Closed_dms_are_logged_not_retried()
    {
        var id = await Create(max: 2);
        await Press(id, "join", "1", "a");
        await Press(id, "join", "2", "b");
        await Press(id, "join", "3", "c");
        await RunOutbox();
        _factory.Twitch.On(OpenDm, HttpStatusCode.OK, """{"id":"dm1"}""").On(DmPost, HttpStatusCode.Forbidden, """{"message":"Cannot send messages to this user","code":50007}""");

        await Press(id, "leave", "1", "a");
        await RunOutbox();
        await RunOutbox();

        (await Db(c => c.OutboxMessages.AsNoTracking().SingleAsync(m => m.Type == SessionNotifications.DmType))).Status.ShouldBe(OutboxStatuses.Failed);
        _factory.Twitch.Calls.Count(c => c.Route == DmPost).ShouldBe(1);
    }

    [Fact]
    public async Task The_reminder_is_sent_once_thirty_minutes_before_and_mentions_the_players()
    {
        var id = await Create(date: "2026-11-28", time: "16:00", addMe: true);
        await Press(id, "join", "1", "a");
        await Press(id, "join", "2", "b");
        await RunOutbox();

        await Reminders();
        (await Db(c => c.OutboxMessages.AsNoTracking().CountAsync(m => m.Type == SessionNotifications.ReminderType))).ShouldBe(0);

        _factory.Clock.Advance(TimeSpan.FromMinutes(45)); // 15:35 in Amsterdam, 25 minutes before
        await Reminders();
        await Reminders();
        await RunOutbox();

        var reminder = _factory.Twitch.Calls.Last(c => c.Route == Post).Body!;
        var json = JsonDocument.Parse(reminder).RootElement;
        json.GetProperty("content").GetString().ShouldBe("Starting in 30 minutes: **Viewer crew #13**. <@1> <@2>");
        json.GetProperty("message_reference").GetProperty("message_id").GetString().ShouldBe("msg1");
        json.GetProperty("allowed_mentions").GetProperty("users").EnumerateArray().Select(u => u.GetString()).ShouldBe(["1", "2"]);
        (await Db(c => c.OutboxMessages.AsNoTracking().CountAsync(m => m.Type == SessionNotifications.ReminderType))).ShouldBe(1);
    }

    [Fact]
    public async Task No_reminder_for_a_cancelled_session()
    {
        var id = await Create(date: "2026-11-28", time: "16:00");
        (await _client.PostAsync($"/api/sessions/{id}/cancel", null)).EnsureSuccessStatusCode();
        _factory.Clock.Advance(TimeSpan.FromMinutes(45));

        await Reminders();

        (await Db(c => c.OutboxMessages.AsNoTracking().CountAsync(m => m.Type == SessionNotifications.ReminderType))).ShouldBe(0);
    }

    private async Task Reminders()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SessionNotifications>().QueueRemindersAsync(CancellationToken.None);
    }
}
