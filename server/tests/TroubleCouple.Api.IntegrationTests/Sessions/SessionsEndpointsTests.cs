using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Api.Controllers;
using TroubleCouple.Api.IntegrationTests.Community;
using TroubleCouple.Api.IntegrationTests.Discord;
using TroubleCouple.Application.Authorization;
using TroubleCouple.Application.Sessions;
using TroubleCouple.Domain.Community;
using TroubleCouple.Domain.Sessions;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Infrastructure.Outbox;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Sessions;

/// <summary>api.md §10: sessions, their Discord post, joins and leaves, results, and the stream calendar.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class SessionsEndpointsTests(PostgresFixture db) : IAsyncLifetime
{
    private const string Post = "POST discord.com/api/v10/channels/" + DiscordSeed.General + "/messages";
    private const string Edit = "PATCH discord.com/api/v10/channels/" + DiscordSeed.General + "/messages/msg1";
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

    private static string Description(string body) =>
        JsonDocument.Parse(body).RootElement.GetProperty("embeds")[0].GetProperty("description").GetString()!;

    private static async Task<JsonElement> Json(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).Clone();

    private object Body(string title = "Viewer crew #13", string date = "2026-12-05", string time = "21:00", int max = 4, bool addMe = true) => new
    {
        categoryId = _game,
        title,
        date,
        time,
        platform = "pc",
        maxPlayers = max,
        voiceChannelId = DiscordSeed.Lobby,
        audience = "everyone",
        notes = "Proximity chat, no backseating.",
        addMe,
    };

    private async Task<JsonElement> Create(object? body = null)
    {
        using var response = await _client.PostAsJsonAsync("/api/sessions", body ?? Body());
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await Json(response);
    }

    private Task<Guid> Member(string discordId, string name) => Db(async c =>
    {
        var m = CommunityMember.FromDiscord(discordId, name, Now, Now);
        c.CommunityMembers.Add(m);
        await c.SaveChangesAsync();
        return m.Id;
    });

    private async Task<JoinResult> JoinAsMember(Guid sessionId, Guid memberId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<SessionService>().JoinCoreAsync(sessionId, memberId, null, ParticipantSources.Discord, CancellationToken.None);
    }

    [Fact]
    public async Task Creating_validates_posts_to_discord_and_adds_a_community_event()
    {
        using var bad = await _client.PostAsJsonAsync("/api/sessions", Body(title: " ", date: "2026-11-27"));
        bad.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var s = await Create();

        s.GetProperty("title").GetString().ShouldBe("Viewer crew #13");
        s.GetProperty("startsAt").GetDateTimeOffset().ShouldBe(new DateTimeOffset(2026, 12, 5, 20, 0, 0, TimeSpan.Zero));
        s.GetProperty("game").GetProperty("name").GetString().ShouldBe("Lethal Company");
        s.GetProperty("voice").GetProperty("name").GetString().ShouldBe("Lobby");
        (s.GetProperty("joined").GetInt32(), s.GetProperty("me").GetString(), s.GetProperty("shownStatus").GetString()).ShouldBe((1, "joined", "open"));
        var id = s.GetProperty("id").GetGuid();
        var ev = await Db(c => c.CommunityEvents.AsNoTracking().SingleAsync());
        (ev.Type, ev.GamingSessionId, ev.Name).ShouldBe((CommunityEventTypes.GamingSession, (Guid?)id, "Viewer crew #13"));

        _factory.Twitch.On(Post, HttpStatusCode.OK, """{"id":"msg1"}""");
        await RunOutbox();
        var post = _factory.Twitch.Calls.Single(c => c.Route == Post).Body!;
        post.ShouldContain("\"title\":\"Viewer crew #13\"");
        Description(post).ShouldBe("Lethal Company · Sat 5 Dec at 21:00 · PC\nVoice: #Lobby\n\nProximity chat, no backseating.\n\n**1/4 players**");
        post.ShouldContain($"\"custom_id\":\"session:{id}:join\"");
        post.ShouldContain($"\"custom_id\":\"session:{id}:leave\"");
        post.ShouldContain("\"allowed_mentions\":{\"parse\":[]}");
        (await Db(c => c.GamingSessions.AsNoTracking().SingleAsync())).DiscordMessageId.ShouldBe("msg1");
        (await Json(await _client.GetAsync($"/api/sessions/{id}"))).GetProperty("discordUrl").GetString()
            .ShouldBe($"https://discord.com/channels/{DiscordSeed.GuildId}/{DiscordSeed.General}/msg1");
    }

    [Fact]
    public async Task Sessions_are_listed_per_tab_with_shown_status_and_my_state()
    {
        await Create(Body(title: "Tonight", date: "2026-11-28", time: "22:00", addMe: false));
        await Create(Body(title: "Next week", date: "2026-12-05"));
        await Db(async c =>
        {
            var past = GamingSession.Create(_game, "Last week", Now.AddDays(1), SessionPlatforms.Pc, 4, await c.Users.Select(u => u.Id).FirstAsync(), null, SessionAudiences.Everyone, null, Now.AddDays(-10));
            c.GamingSessions.Add(past);
            await c.SaveChangesAsync();
            await c.Database.ExecuteSqlInterpolatedAsync($"UPDATE gaming_sessions SET starts_at = {Now.AddDays(-7)} WHERE id = {past.Id}");
            return 0;
        });

        var upcoming = await Json(await _client.GetAsync("/api/sessions?tab=upcoming"));
        upcoming.EnumerateArray().Select(s => (s.GetProperty("title").GetString(), s.GetProperty("shownStatus").GetString())).ShouldBe([("Tonight", "soon"), ("Next week", "open")]);
        var mine = await Json(await _client.GetAsync("/api/sessions?tab=mine"));
        // The host sees their own sessions under "Joined by me" too.
        mine.EnumerateArray().Select(s => s.GetProperty("title").GetString()).ShouldBe(["Tonight", "Next week"]);
        upcoming[0].GetProperty("me").ValueKind.ShouldBe(JsonValueKind.Null);
        var past = await Json(await _client.GetAsync("/api/sessions?tab=past"));
        past.EnumerateArray().Select(s => s.GetProperty("title").GetString()).ShouldBe(["Last week"]);
    }

    [Fact]
    public async Task Max_players_cannot_drop_below_joined_and_stale_edits_are_refused()
    {
        var s = await Create();
        var id = s.GetProperty("id").GetGuid();
        await JoinAsMember(id, await Member("55", "panda"));
        using var get = await _client.GetAsync($"/api/sessions/{id}");
        var etag = get.Headers.ETag!.Tag;

        using var tooSmall = new HttpRequestMessage(HttpMethod.Put, $"/api/sessions/{id}") { Content = JsonContent.Create(Body(max: 1)) };
        tooSmall.Headers.TryAddWithoutValidation("If-Match", etag);
        using var small = await _client.SendAsync(tooSmall);
        small.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var ok = new HttpRequestMessage(HttpMethod.Put, $"/api/sessions/{id}") { Content = JsonContent.Create(Body(title: "Renamed", max: 2)) };
        ok.Headers.TryAddWithoutValidation("If-Match", etag);
        using var saved = await _client.SendAsync(ok);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Db(c => c.CommunityEvents.AsNoTracking().SingleAsync())).Name.ShouldBe("Renamed");

        using var stale = new HttpRequestMessage(HttpMethod.Put, $"/api/sessions/{id}") { Content = JsonContent.Create(Body(title: "Again", max: 3)) };
        stale.Headers.TryAddWithoutValidation("If-Match", etag);
        using var refused = await _client.SendAsync(stale);
        refused.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
        (await Json(refused)).GetProperty("title").GetString().ShouldBe("This session changed in another tab. Reload to see the latest version");

        (await Json(small)).GetProperty("errors").GetProperty("maxPlayers")[0].GetString().ShouldBe("2 players already joined. Keep at least 2 slots.");
    }

    [Fact]
    public async Task Cancelling_edits_the_post_and_removes_the_community_event()
    {
        var id = (await Create()).GetProperty("id").GetGuid();
        _factory.Twitch.On(Post, HttpStatusCode.OK, """{"id":"msg1"}""").On(Edit, HttpStatusCode.OK, "{}");
        await RunOutbox();

        using var response = await _client.PostAsync($"/api/sessions/{id}/cancel", null);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await RunOutbox();

        var edit = _factory.Twitch.Calls.Single(c => c.Route == Edit).Body!;
        edit.ShouldContain("\"title\":\"Cancelled: Viewer crew #13\"");
        edit.ShouldContain("\"components\":[]");
        (await Db(c => c.CommunityEvents.AsNoTracking().CountAsync())).ShouldBe(0);
        (await Json(await _client.GetAsync("/api/sessions?tab=upcoming"))).GetArrayLength().ShouldBe(0);
        using var join = await _client.PostAsync($"/api/sessions/{id}/join", null);
        join.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Json(join)).GetProperty("title").GetString().ShouldBe("This session was cancelled.");
    }

    [Fact]
    public async Task Two_joins_for_the_last_slot_fill_it_once()
    {
        // A hub click and a Discord button for the last open slot at the same moment.
        var id = (await Create(Body(max: 2, addMe: false))).GetProperty("id").GetGuid();
        await JoinAsMember(id, await Member("55", "first"));
        var racer = await Member("56", "racer");

        var hub = _client.PostAsync($"/api/sessions/{id}/join", null);
        var discord = JoinAsMember(id, racer);
        await Task.WhenAll(hub, discord);

        var participants = await Db(c => c.SessionParticipants.AsNoTracking().Where(p => p.SessionId == id).ToListAsync());
        participants.Count(p => p.Status == ParticipantStatuses.Joined).ShouldBe(2);
        participants.Single(p => p.Status == ParticipantStatuses.Waitlisted).WaitlistPosition.ShouldBe(1);
        (await hub).Dispose();
    }

    [Fact]
    public async Task An_edit_waits_for_a_join_in_progress_and_counts_it()
    {
        // Review I1: a Discord join holds the session lock while the host lowers max players to the old count.
        var id = (await Create(Body(max: 4))).GetProperty("id").GetGuid(); // the host plays: 1 joined
        await JoinAsMember(id, await Member("55", "first"));
        await JoinAsMember(id, await Member("56", "second"));
        var fourth = await Member("57", "fourth");
        using var get = await _client.GetAsync($"/api/sessions/{id}");
        var etag = get.Headers.ETag!.Tag;

        await using var scope = _factory.Services.CreateAsyncScope();
        var holder = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await holder.Database.BeginTransactionAsync();
        await holder.LockSessionAsync(id, CancellationToken.None);
        var locked = await holder.GamingSessions.Include(x => x.Participants).SingleAsync(x => x.Id == id);
        locked.Join(fourth, null, ParticipantSources.Discord, Now);
        await holder.SaveChangesAsync();

        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/sessions/{id}") { Content = JsonContent.Create(Body(max: 3)) };
        request.Headers.TryAddWithoutValidation("If-Match", etag);
        var edit = _client.SendAsync(request);
        await Task.Delay(500);
        await transaction.CommitAsync();

        using var answer = await edit;
        answer.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Json(answer)).GetProperty("errors").GetProperty("maxPlayers")[0].GetString().ShouldBe("4 players already joined. Keep at least 4 slots.");
        (await Db(c => c.GamingSessions.AsNoTracking().SingleAsync(x => x.Id == id))).MaxPlayers.ShouldBe(4);
    }

    [Fact]
    public async Task A_session_that_started_cannot_be_cancelled()
    {
        var id = (await Create(Body(date: "2026-11-29", time: "10:00"))).GetProperty("id").GetGuid();
        _factory.Clock.Advance(TimeSpan.FromDays(2));

        using var cancel = await _client.PostAsync($"/api/sessions/{id}/cancel", null);

        cancel.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Json(cancel)).GetProperty("title").GetString().ShouldBe("This session already started.");
    }

    [Fact]
    public async Task Join_and_leave_answer_the_state_and_update_the_post()
    {
        var id = (await Create(Body(max: 2, addMe: false))).GetProperty("id").GetGuid();
        _factory.Twitch.On(Post, HttpStatusCode.OK, """{"id":"msg1"}""").On(Edit, HttpStatusCode.OK, "{}");
        await RunOutbox();
        await JoinAsMember(id, await Member("55", "first"));
        await JoinAsMember(id, await Member("56", "second"));

        using var join = await _client.PostAsync($"/api/sessions/{id}/join", null);
        (await Json(join)).ShouldSatisfyAllConditions(
            j => j.GetProperty("status").GetString().ShouldBe("waitlisted"),
            j => j.GetProperty("position").GetInt32().ShouldBe(1));
        await RunOutbox();
        Description(_factory.Twitch.Calls.Last(c => c.Route == Edit).Body!).ShouldEndWith("**2/2 players** · 1 waiting");

        using var leave = await _client.DeleteAsync($"/api/sessions/{id}/join");
        (await Json(leave)).GetProperty("status").GetString().ShouldBe("left");
        (await Db(c => c.SessionParticipants.CountAsync(p => p.SessionId == id))).ShouldBe(2);
    }

    [Fact]
    public async Task A_result_and_mvp_complete_a_past_session()
    {
        var id = (await Create(Body(date: "2026-11-28", time: "15:00"))).GetProperty("id").GetGuid();
        var player = (await Db(c => c.SessionParticipants.AsNoTracking().SingleAsync(p => p.SessionId == id))).Id;
        using var early = await _client.PutAsJsonAsync($"/api/sessions/{id}/result", new { result = "Won", mvpParticipantId = player });
        early.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        _factory.Clock.Advance(TimeSpan.FromHours(3));
        using var response = await _client.PutAsJsonAsync($"/api/sessions/{id}/result", new { result = "3 of 4 missions cleared", mvpParticipantId = player });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var past = (await Json(await _client.GetAsync("/api/sessions?tab=past")))[0];
        past.GetProperty("result").GetString().ShouldBe("3 of 4 missions cleared");
        past.GetProperty("mvp").GetProperty("name").GetString().ShouldBe("TroubleCouple");
        past.GetProperty("status").GetString().ShouldBe(SessionStatuses.Completed);
    }

    [Fact]
    public async Task The_stream_calendar_includes_sessions()
    {
        var id = (await Create()).GetProperty("id").GetGuid();

        var calendar = await Json(await _client.GetAsync("/api/streams?from=2026-12-01&to=2026-12-08"));

        var session = calendar.GetProperty("sessions").EnumerateArray().Single();
        (session.GetProperty("id").GetGuid(), session.GetProperty("title").GetString(), session.GetProperty("game").GetString()).ShouldBe((id, "Viewer crew #13", "Lethal Company"));
    }

    [Fact]
    public async Task Moderators_without_the_sessions_area_read_and_join_but_cannot_write()
    {
        // Review M11: a real moderator request through the whole policy pipeline, not reflection.
        var id = (await Create(Body(addMe: false))).GetProperty("id").GetGuid();
        var (moderator, restore) = await _factory.CreateModeratorClientAsync();
        await using (restore)
        using (moderator)
        {
            (await moderator.GetAsync("/api/sessions?tab=upcoming")).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await moderator.PostAsync($"/api/sessions/{id}/join", null)).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await moderator.PostAsJsonAsync("/api/sessions", Body())).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await moderator.PostAsync($"/api/sessions/{id}/cancel", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await moderator.PutAsJsonAsync($"/api/sessions/{id}/result", new { result = "x" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task The_session_lock_makes_a_second_join_wait_for_the_first()
    {
        // Review M12: deterministic. A join holds the lock for the last slot; a second join must wait and then be waitlisted.
        var id = (await Create(Body(max: 2, addMe: false))).GetProperty("id").GetGuid();
        await JoinAsMember(id, await Member("55", "first"));
        var holderMember = await Member("56", "holder");
        var racer = await Member("57", "racer");

        await using var scope = _factory.Services.CreateAsyncScope();
        var holder = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await holder.Database.BeginTransactionAsync();
        await holder.LockSessionAsync(id, CancellationToken.None);
        var locked = await holder.GamingSessions.Include(x => x.Participants).SingleAsync(x => x.Id == id);
        locked.Join(holderMember, null, ParticipantSources.Discord, Now);
        await holder.SaveChangesAsync();

        var second = JoinAsMember(id, racer);
        await Task.Delay(500);
        second.IsCompleted.ShouldBeFalse();
        await transaction.CommitAsync();

        (await second).ShouldBe(new JoinResult(ParticipantStatuses.Waitlisted, 1, true));
    }
}
