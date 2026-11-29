using System.Net;
using Microsoft.Extensions.Options;
using Shouldly;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Integrations.Twitch;

namespace TroubleCouple.Integrations.Tests.Twitch;

/// <summary>Community reads and moderation writes (Phase 8), with the broadcaster as moderator.</summary>
public sealed class TwitchCommunityApiTests
{
    private sealed class Tokens : ITwitchTokens
    {
        public Task<TwitchCredentials> GetAsync(CancellationToken cancellationToken) => Task.FromResult(new TwitchCredentials("1357020422", "token"));

        public Task<TwitchCredentials> RefreshAsync(CancellationToken cancellationToken) => GetAsync(cancellationToken);

        public Task MarkInvalidAsync(string message, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private readonly FakeHttp _http = new();

    private TwitchApi Api() => new(new HttpClient(_http) { BaseAddress = new Uri("https://api.twitch.tv/helix/") }, new Tokens(), Options.Create(new TwitchOptions { ClientId = "client-id" }));

    private string Url(int i) => _http.Sent[i].Request.RequestUri!.ToString();

    [Fact]
    public async Task Followers_follow_the_cursor()
    {
        _http.Reply(HttpStatusCode.OK, """{"data":[{"user_id":"1","user_login":"pixelpanda_","user_name":"PixelPanda_","followed_at":"2025-03-01T10:00:00Z"}],"pagination":{"cursor":"abc"}}""");
        _http.Reply(HttpStatusCode.OK, """{"data":[{"user_id":"2","user_login":"nightowl","user_name":"NightOwl","followed_at":"2026-01-01T10:00:00Z"}],"pagination":{}}""");

        var followers = await Api().GetFollowersAsync(CancellationToken.None);

        followers.Select(f => f.Login).ShouldBe(["pixelpanda_", "nightowl"]);
        followers[0].ShouldBe(new TwitchFollower("1", "pixelpanda_", "PixelPanda_", new DateTimeOffset(2025, 3, 1, 10, 0, 0, TimeSpan.Zero)));
        Url(0).ShouldBe("https://api.twitch.tv/helix/channels/followers?broadcaster_id=1357020422&first=100");
        Url(1).ShouldBe("https://api.twitch.tv/helix/channels/followers?broadcaster_id=1357020422&first=100&after=abc");
    }

    [Fact]
    public async Task Subscribers_vips_mods_and_chatters_are_read()
    {
        _http.Reply(HttpStatusCode.OK, """{"data":[{"user_id":"1","user_login":"pixelpanda_","user_name":"PixelPanda_","tier":"2000"}],"pagination":{}}""");
        _http.Reply(HttpStatusCode.OK, """{"data":[{"user_id":"3","user_login":"vip_vicky","user_name":"Vip_Vicky"}],"pagination":{}}""");
        _http.Reply(HttpStatusCode.OK, """{"data":[{"user_id":"4","user_login":"modmike","user_name":"ModMike"}],"pagination":{}}""");
        _http.Reply(HttpStatusCode.OK, """{"data":[{"user_id":"5","user_login":"lurker","user_name":"Lurker"}],"pagination":{},"total":1}""");

        var api = Api();
        (await api.GetSubscribersAsync(CancellationToken.None)).Single().ShouldBe(new TwitchSubscriber("1", "pixelpanda_", "PixelPanda_", "2000"));
        (await api.GetVipsAsync(CancellationToken.None)).Single().Login.ShouldBe("vip_vicky");
        (await api.GetModeratorsAsync(CancellationToken.None)).Single().Login.ShouldBe("modmike");
        (await api.GetChattersAsync(CancellationToken.None)).Single().ShouldBe(new TwitchUserRef("5", "lurker", "Lurker"));

        Url(0).ShouldBe("https://api.twitch.tv/helix/subscriptions?broadcaster_id=1357020422&first=100");
        Url(1).ShouldBe("https://api.twitch.tv/helix/channels/vips?broadcaster_id=1357020422&first=100");
        Url(2).ShouldBe("https://api.twitch.tv/helix/moderation/moderators?broadcaster_id=1357020422&first=100");
        Url(3).ShouldBe("https://api.twitch.tv/helix/chat/chatters?broadcaster_id=1357020422&moderator_id=1357020422&first=1000");
    }

    [Fact]
    public async Task Banned_list_leaves_out_timeouts()
    {
        _http.Reply(HttpStatusCode.OK, """
            {"data":[
              {"user_id":"7","user_login":"toxic_tony99","user_name":"toxic_tony99","expires_at":"","created_at":"2026-11-20T10:00:00Z"},
              {"user_id":"8","user_login":"timeout_tim","user_name":"timeout_tim","expires_at":"2026-11-28T14:00:00Z","created_at":"2026-11-28T13:50:00Z"}
            ],"pagination":{}}
            """);

        var banned = await Api().GetBannedAsync(CancellationToken.None);

        banned.Single().ShouldBe(new TwitchBan("7", "toxic_tony99", "toxic_tony99", new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.Zero), null));
        Url(0).ShouldBe("https://api.twitch.tv/helix/moderation/banned?broadcaster_id=1357020422&first=100");
    }

    [Fact]
    public async Task A_timeout_is_a_ban_with_a_duration()
    {
        _http.Reply(HttpStatusCode.OK, """{"data":[{}]}""");
        _http.Reply(HttpStatusCode.OK, """{"data":[{}]}""");

        await Api().BanAsync("7", 600, "Held by AutoMod: swearing", CancellationToken.None);
        await Api().BanAsync("7", null, "Spam bot", CancellationToken.None);

        Url(0).ShouldBe("https://api.twitch.tv/helix/moderation/bans?broadcaster_id=1357020422&moderator_id=1357020422");
        _http.Sent[0].Request.Method.ShouldBe(HttpMethod.Post);
        _http.Sent[0].Body.ShouldBe("""{"data":{"user_id":"7","duration":600,"reason":"Held by AutoMod: swearing"}}""");
        _http.Sent[1].Body.ShouldBe("""{"data":{"user_id":"7","reason":"Spam bot"}}""");
    }

    [Fact]
    public async Task Unban_and_vip_calls_name_the_user()
    {
        _http.Reply(HttpStatusCode.NoContent, "");
        _http.Reply(HttpStatusCode.NoContent, "");
        _http.Reply(HttpStatusCode.NoContent, "");

        var api = Api();
        await api.UnbanAsync("7", CancellationToken.None);
        await api.AddVipAsync("3", CancellationToken.None);
        await api.RemoveVipAsync("3", CancellationToken.None);

        _http.Sent[0].Request.Method.ShouldBe(HttpMethod.Delete);
        Url(0).ShouldBe("https://api.twitch.tv/helix/moderation/bans?broadcaster_id=1357020422&moderator_id=1357020422&user_id=7");
        _http.Sent[1].Request.Method.ShouldBe(HttpMethod.Post);
        Url(1).ShouldBe("https://api.twitch.tv/helix/channels/vips?broadcaster_id=1357020422&user_id=3");
        _http.Sent[2].Request.Method.ShouldBe(HttpMethod.Delete);
        Url(2).ShouldBe("https://api.twitch.tv/helix/channels/vips?broadcaster_id=1357020422&user_id=3");
    }

    [Fact]
    public async Task AutoMod_allow_sends_the_moderator_and_message()
    {
        _http.Reply(HttpStatusCode.NoContent, "");
        _http.Reply(HttpStatusCode.NoContent, "");

        await Api().ResolveAutoModAsync("msg-1", allow: true, CancellationToken.None);
        await Api().ResolveAutoModAsync("msg-2", allow: false, CancellationToken.None);

        Url(0).ShouldBe("https://api.twitch.tv/helix/moderation/automod/message");
        _http.Sent[0].Body.ShouldBe("""{"user_id":"1357020422","msg_id":"msg-1","action":"ALLOW"}""");
        _http.Sent[1].Body.ShouldBe("""{"user_id":"1357020422","msg_id":"msg-2","action":"DENY"}""");
    }

    [Fact]
    public async Task Twitch_refusals_carry_twitchs_message()
    {
        _http.Reply(HttpStatusCode.BadRequest, """{"error":"Bad Request","status":400,"message":"The user specified in the user_id field may not be banned."}""");

        var e = await Should.ThrowAsync<TwitchApiException>(() => Api().BanAsync("4", null, "test", CancellationToken.None));

        e.Status.ShouldBe(400);
        e.Message.ShouldBe("The user specified in the user_id field may not be banned.");
    }
}
