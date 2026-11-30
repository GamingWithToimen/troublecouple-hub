using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using Shouldly;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Discord;
using TroubleCouple.Integrations.Discord;
using TroubleCouple.Integrations.Tests.Twitch;

namespace TroubleCouple.Integrations.Tests.Discord;

public sealed class DiscordApiTests
{
    private readonly FakeHttp _http = new();

    private DiscordApi Api() => new(
        new HttpClient(_http) { BaseAddress = new Uri("https://discord.com/api/v10/") },
        Options.Create(new DiscordOptions { ClientId = "1111", ClientSecret = "s", BotToken = "test-bot", RedirectUri = "http://localhost/cb" }));

    [Fact]
    public async Task Bot_calls_send_the_bot_token()
    {
        _http.Reply(HttpStatusCode.OK, """[{"id":"1","name":"Stream Pings","color":16498468,"position":3,"managed":false}]""");

        var roles = await Api().GetRolesAsync("42", CancellationToken.None);

        roles.Single().Name.ShouldBe("Stream Pings");
        _http.Sent[0].Request.Headers.Authorization!.ToString().ShouldBe("Bot test-bot");
        _http.Sent[0].Request.RequestUri!.ToString().ShouldBe("https://discord.com/api/v10/guilds/42/roles");
    }

    [Fact]
    public async Task Guild_is_read_with_counts()
    {
        _http.Reply(HttpStatusCode.OK, """{"id":"42","name":"TroubleCouple Clubhouse","icon":"abc","premium_tier":2,"premium_subscription_count":9,"approximate_member_count":3184,"approximate_presence_count":248}""");

        var guild = await Api().GetGuildAsync("42", CancellationToken.None);

        _http.Sent[0].Request.RequestUri!.Query.ShouldBe("?with_counts=true");
        guild.ShouldBe(guild with { Name = "TroubleCouple Clubhouse", PremiumTier = 2, PremiumSubscriptionCount = 9, MemberCount = 3184, PresenceCount = 248 });
        guild.IconUrl.ShouldBe("https://cdn.discordapp.com/icons/42/abc.png");
        // Snowflake 42 → created at the Discord epoch (2015-01-01).
        guild.CreatedAt.Year.ShouldBe(2015);
    }

    [Fact]
    public async Task Posting_sends_explicit_allowed_mentions()
    {
        _http.Reply(HttpStatusCode.OK, """{"id":"777"}""");

        var id = await Api().PostMessageAsync("9", new DiscordOutgoingMessage("Hey <@&123>! @everyone", null, DiscordMention.Parse("role:123")), CancellationToken.None);

        id.ShouldBe("777");
        _http.Sent[0].Body!.ShouldContain("\"allowed_mentions\":{\"parse\":[],\"roles\":[\"123\"]}");
    }

    [Fact]
    public async Task Files_are_sent_as_multipart()
    {
        _http.Reply(HttpStatusCode.OK, """{"id":"778"}""");
        var file = new DiscordAttachment("Cake fail.mp4", () => new MemoryStream(Encoding.ASCII.GetBytes("mp4!")));

        await Api().PostMessageAsync("9", new DiscordOutgoingMessage("Cake fail", null, DiscordMention.Parse("none"), file), CancellationToken.None);

        var sent = _http.Sent[0];
        sent.Request.Content!.Headers.ContentType!.MediaType.ShouldBe("multipart/form-data");
        sent.Body!.ShouldContain("name=payload_json");
        sent.Body!.ShouldContain("name=\"files[0]\"; filename=\"Cake fail.mp4\"");
        sent.Body!.ShouldContain("mp4!");
    }

    [Fact]
    public async Task Rate_limits_and_lost_access_become_their_own_errors()
    {
        _http.Reply(HttpStatusCode.TooManyRequests, """{"message":"You are being rate limited.","retry_after":1.5,"global":false}""")
            .Reply(HttpStatusCode.Forbidden, """{"message":"Missing Access","code":50001}""")
            .Reply(HttpStatusCode.BadRequest, """{"message":"Invalid Form Body","code":50035}""");
        var api = Api();
        var none = new DiscordOutgoingMessage("x", null, DiscordMention.Parse("none"));

        (await Should.ThrowAsync<DiscordRateLimitedException>(() => api.PostMessageAsync("9", none, CancellationToken.None))).RetryAfter.ShouldBe(TimeSpan.FromSeconds(1.5));
        await Should.ThrowAsync<DiscordNotConnectedException>(() => api.PostMessageAsync("9", none, CancellationToken.None));
        var bad = await Should.ThrowAsync<DiscordApiException>(() => api.PostMessageAsync("9", none, CancellationToken.None));
        bad.IsTransient.ShouldBeFalse();
        bad.Message.ShouldBe("Discord refused the request: Invalid Form Body");
    }

    [Fact]
    public async Task Without_a_bot_token_nothing_is_sent()
    {
        var api = new DiscordApi(new HttpClient(_http), Options.Create(new DiscordOptions()));

        api.IsConfigured.ShouldBeFalse();
        await Should.ThrowAsync<DiscordNotConnectedException>(() => api.GetRolesAsync("42", CancellationToken.None));
        _http.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task Exchanging_the_install_code_returns_the_guild()
    {
        _http.Reply(HttpStatusCode.OK, """{"access_token":"user-token","token_type":"Bearer","guild":{"id":"42","name":"TroubleCouple Clubhouse"}}""");

        var token = await Api().ExchangeCodeAsync("abc", CancellationToken.None);

        token.ShouldBe(new DiscordUserToken("user-token", "42"));
        var body = _http.Sent[0].Body!;
        body.ShouldContain("grant_type=authorization_code");
        body.ShouldContain("redirect_uri=http%3A%2F%2Flocalhost%2Fcb");
        _http.Sent[0].Request.Headers.Authorization!.Scheme.ShouldBe("Basic");
    }

    [Fact]
    public async Task Channel_history_pages_after_a_time_until_a_short_page()
    {
        var after = new DateTimeOffset(2026, 11, 27, 23, 0, 0, TimeSpan.Zero);
        var first = (ulong)(after.ToUnixTimeMilliseconds() - 1420070400000) << 22;
        // Discord answers newest first; the next page starts after the highest id.
        var page1 = string.Join(",", Enumerable.Range(1, 100).Reverse().Select(i => $$"""{"id":"{{first + (ulong)i}}","timestamp":"2026-11-28T10:{{i % 60:00}}:00+00:00"}"""));
        _http.Reply(HttpStatusCode.OK, $"[{page1}]");
        _http.Reply(HttpStatusCode.OK, $$"""[{"id":"{{first + 102}}","timestamp":"2026-11-28T12:00:00.123000+00:00"},{"id":"{{first + 101}}","timestamp":"2026-11-28T11:00:00+00:00"}]""");

        var stamps = await Api().GetMessageTimesAsync("9", after, CancellationToken.None);

        stamps.Count.ShouldBe(102);
        stamps.Max().ShouldBe(new DateTimeOffset(2026, 11, 28, 12, 0, 0, 123, TimeSpan.Zero));
        _http.Sent.Count.ShouldBe(2);
        _http.Sent[0].Request.RequestUri!.ToString().ShouldBe($"https://discord.com/api/v10/channels/9/messages?after={first}&limit=100");
        _http.Sent[1].Request.RequestUri!.Query.ShouldBe($"?after={first + 100}&limit=100");
    }

    [Fact]
    public async Task Discord_members_page_with_after_and_skip_bots()
    {
        var page1 = string.Join(",", Enumerable.Range(1, 1000).Select(i =>
            $$"""{"user":{"id":"{{i}}","username":"user{{i}}","global_name":null,"bot":{{(i == 2 ? "true" : "false")}}},"nick":{{(i == 1 ? "\"Nicky\"" : "null")}},"joined_at":"2026-01-0{{(i % 9) + 1}}T10:00:00.000000+00:00"}"""));
        _http.Reply(HttpStatusCode.OK, $"[{page1}]");
        _http.Reply(HttpStatusCode.OK, """[{"user":{"id":"1001","username":"nightowl","global_name":"Night Owl"},"joined_at":"2026-11-27T10:00:00+00:00"}]""");

        var members = await Api().GetMembersAsync("42", CancellationToken.None);

        members.Count.ShouldBe(1000);
        members.ShouldNotContain(m => m.UserId == "2");
        members[0].ShouldBe(new DiscordMemberInfo("1", "user1", "Nicky", new DateTimeOffset(2026, 1, 2, 10, 0, 0, TimeSpan.Zero), false));
        members[^1].DisplayName.ShouldBe("Night Owl");
        _http.Sent[0].Request.RequestUri!.ToString().ShouldBe("https://discord.com/api/v10/guilds/42/members?limit=1000");
        _http.Sent[1].Request.RequestUri!.Query.ShouldBe("?limit=1000&after=1000");
    }

    [Fact]
    public async Task Member_moderation_calls()
    {
        for (var i = 0; i < 6; i++)
        {
            _http.Reply(HttpStatusCode.NoContent, "");
        }

        var api = Api();
        await api.TimeoutMemberAsync("42", "7", new DateTimeOffset(2026, 11, 28, 14, 0, 0, TimeSpan.Zero), CancellationToken.None);
        await api.TimeoutMemberAsync("42", "7", null, CancellationToken.None);
        await api.BanMemberAsync("42", "7", "Spam bot", CancellationToken.None);
        await api.UnbanMemberAsync("42", "7", CancellationToken.None);
        await api.AddMemberRoleAsync("42", "7", "99", CancellationToken.None);
        await api.RemoveMemberRoleAsync("42", "7", "99", CancellationToken.None);

        _http.Sent[0].Request.Method.ShouldBe(HttpMethod.Patch);
        _http.Sent[0].Request.RequestUri!.ToString().ShouldBe("https://discord.com/api/v10/guilds/42/members/7");
        _http.Sent[0].Body.ShouldBe("""{"communication_disabled_until":"2026-11-28T14:00:00.000Z"}""");
        _http.Sent[1].Body.ShouldBe("""{"communication_disabled_until":null}""");
        _http.Sent[2].Request.Method.ShouldBe(HttpMethod.Put);
        _http.Sent[2].Request.RequestUri!.ToString().ShouldBe("https://discord.com/api/v10/guilds/42/bans/7");
        _http.Sent[2].Request.Headers.GetValues("X-Audit-Log-Reason").Single().ShouldBe("Spam%20bot");
        _http.Sent[3].Request.Method.ShouldBe(HttpMethod.Delete);
        _http.Sent[4].Request.Method.ShouldBe(HttpMethod.Put);
        _http.Sent[4].Request.RequestUri!.ToString().ShouldBe("https://discord.com/api/v10/guilds/42/members/7/roles/99");
        _http.Sent[5].Request.Method.ShouldBe(HttpMethod.Delete);
    }

    [Fact]
    public async Task Scheduled_event_is_external_with_an_end_time()
    {
        _http.Reply(HttpStatusCode.OK, """{"id":"5555"}""");
        var start = new DateTimeOffset(2026, 12, 16, 19, 30, 0, TimeSpan.Zero);

        var id = await Api().CreateScheduledEventAsync("42", "Movie night", start, start.AddHours(2), "TroubleCouple Hub", CancellationToken.None);

        id.ShouldBe("5555");
        _http.Sent[0].Request.RequestUri!.ToString().ShouldBe("https://discord.com/api/v10/guilds/42/scheduled-events");
        _http.Sent[0].Body.ShouldBe(
            """{"name":"Movie night","scheduled_start_time":"2026-12-16T19:30:00.000Z","scheduled_end_time":"2026-12-16T21:30:00.000Z","privacy_level":2,"entity_type":3,"entity_metadata":{"location":"TroubleCouple Hub"}}""");
    }

    [Fact]
    public async Task Buttons_are_sent_as_one_action_row()
    {
        _http.Reply(HttpStatusCode.OK, """{"id":"777"}""");

        await Api().PostMessageAsync("9", new DiscordOutgoingMessage("", null, DiscordMention.Parse("none"),
            Buttons: [new DiscordButton("session:1:join", "Join", true), new DiscordButton("session:1:leave", "Leave", false)]), CancellationToken.None);

        _http.Sent[0].Body!.ShouldContain(
            "\"components\":[{\"type\":1,\"components\":[{\"type\":2,\"style\":1,\"label\":\"Join\",\"custom_id\":\"session:1:join\"},{\"type\":2,\"style\":2,\"label\":\"Leave\",\"custom_id\":\"session:1:leave\"}]}]");
    }

    [Fact]
    public async Task An_edit_without_buttons_clears_them()
    {
        _http.Reply(HttpStatusCode.OK, "{}");

        await Api().EditMessageAsync("9", "777", new DiscordOutgoingMessage("", null, DiscordMention.Parse("none"), Buttons: []), CancellationToken.None);

        _http.Sent[0].Body!.ShouldContain("\"components\":[]");
    }

    [Fact]
    public async Task A_reply_references_the_message()
    {
        _http.Reply(HttpStatusCode.OK, """{"id":"778"}""");

        await Api().PostMessageAsync("9", new DiscordOutgoingMessage("Starting", null, DiscordMention.Users(["55", "66"]), ReplyToMessageId: "777"), CancellationToken.None);

        var body = _http.Sent[0].Body!;
        body.ShouldContain("\"message_reference\":{\"message_id\":\"777\",\"fail_if_not_exists\":false}");
        body.ShouldContain("\"allowed_mentions\":{\"parse\":[],\"users\":[\"55\",\"66\"]}");
    }

    [Fact]
    public async Task Interaction_answers_are_ephemeral_and_mention_nobody()
    {
        _http.Reply(HttpStatusCode.NoContent, "");

        await Api().RespondToInteractionAsync("123", "tok", "You're in. See you at 21:00!", CancellationToken.None);

        _http.Sent[0].Request.RequestUri!.ToString().ShouldBe("https://discord.com/api/v10/interactions/123/tok/callback");
        using var doc = System.Text.Json.JsonDocument.Parse(_http.Sent[0].Body!);
        var data = doc.RootElement.GetProperty("data");
        (doc.RootElement.GetProperty("type").GetInt32(), data.GetProperty("content").GetString(), data.GetProperty("flags").GetInt32()).ShouldBe((4, "You're in. See you at 21:00!", 64));
        data.GetProperty("allowed_mentions").GetProperty("parse").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task A_dm_opens_the_channel_then_posts()
    {
        _http.Reply(HttpStatusCode.OK, """{"id":"dm1"}""");
        _http.Reply(HttpStatusCode.OK, """{"id":"msg1"}""");

        await Api().SendDirectMessageAsync("55", "A slot opened", CancellationToken.None);

        _http.Sent[0].Request.RequestUri!.ToString().ShouldBe("https://discord.com/api/v10/users/@me/channels");
        _http.Sent[0].Body.ShouldBe("""{"recipient_id":"55"}""");
        _http.Sent[1].Request.RequestUri!.ToString().ShouldBe("https://discord.com/api/v10/channels/dm1/messages");
        _http.Sent[1].Body!.ShouldContain("\"content\":\"A slot opened\"");
    }

    [Fact]
    public async Task Closed_dms_throw_a_discord_api_exception()
    {
        _http.Reply(HttpStatusCode.OK, """{"id":"dm1"}""");
        _http.Reply(HttpStatusCode.Forbidden, """{"message":"Cannot send messages to this user","code":50007}""");

        var e = await Should.ThrowAsync<DiscordApiException>(() => Api().SendDirectMessageAsync("55", "A slot opened", CancellationToken.None));

        e.Status.ShouldBe(403);
    }

    [Fact]
    public void User_mentions_allow_exactly_those_users()
    {
        var m = DiscordMention.Users(["55"]);
        (m.AllowedParse.Count, m.AllowedRoles.Count, m.AllowedUsers.Single()).ShouldBe((0, 0, "55"));
    }
}
