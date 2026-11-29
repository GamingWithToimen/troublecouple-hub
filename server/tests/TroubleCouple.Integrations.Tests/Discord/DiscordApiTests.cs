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
}
