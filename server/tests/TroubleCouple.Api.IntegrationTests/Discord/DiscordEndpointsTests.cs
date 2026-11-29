using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Discord;
using TroubleCouple.Domain.Discord;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Discord;

/// <summary>The Discord page's data (api.md §9).</summary>
[Collection(DatabaseCollection.Name)]
public sealed class DiscordEndpointsTests(PostgresFixture db) : IAsyncLifetime
{
    // The test clock is 2026-11-28 13:50 UTC: Saturday 28 Nov in Amsterdam.
    private static readonly DateOnly Today = new(2026, 11, 28);
    private HubFactory _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await DiscordSeed.ResetAsync(_factory);
        _client = await _factory.CreateSignedInClientAsync();
        await DiscordSeed.ConnectAsync(_factory);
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

    private Task<JsonElement> Get(string path) => _client.GetFromJsonAsync<JsonElement>(new Uri(path, UriKind.Relative));

    private Task Stats(params DiscordDailyStats[] days) => Db(c =>
    {
        c.DiscordDailyStats.AddRange(days);
        return c.SaveChangesAsync();
    });

    [Fact]
    public async Task Server_header_counts_this_weeks_joins_and_leaves()
    {
        await Stats(
            new DiscordDailyStats { Date = Today, Joins = 5, Leaves = 1, Messages = 10 },
            new DiscordDailyStats { Date = Today.AddDays(-6), Joins = 36, Leaves = 5, Messages = 10 },
            new DiscordDailyStats { Date = Today.AddDays(-7), Joins = 100, Leaves = 100 });

        var server = await Get("/api/discord/server");

        server.GetProperty("name").GetString().ShouldBe("TroubleCouple Clubhouse");
        server.GetProperty("members").GetInt32().ShouldBe(3184);
        server.GetProperty("online").GetInt32().ShouldBe(248);
        server.GetProperty("joinedThisWeek").GetInt32().ShouldBe(41);
        server.GetProperty("leftThisWeek").GetInt32().ShouldBe(6);
        server.GetProperty("boostTier").GetInt32().ShouldBe(2);
        server.GetProperty("boostCount").GetInt32().ShouldBe(9);
    }

    [Fact]
    public async Task Activity_fills_missing_days_with_zero()
    {
        await Stats(new DiscordDailyStats { Date = Today, Messages = 1932 }, new DiscordDailyStats { Date = Today.AddDays(-2), Messages = 2620 });

        var activity = await Get("/api/discord/activity?days=14");

        var days = activity.GetProperty("days").EnumerateArray().ToList();
        days.Count.ShouldBe(14);
        days[^1].GetProperty("date").GetString().ShouldBe("2026-11-28");
        days[^1].GetProperty("messages").GetInt32().ShouldBe(1932);
        days[^2].GetProperty("messages").GetInt32().ShouldBe(0);
        days[^3].GetProperty("messages").GetInt32().ShouldBe(2620);
        activity.GetProperty("messagesToday").GetInt32().ShouldBe(1932);
        activity.GetProperty("online").GetInt32().ShouldBe(248);
    }

    [Fact]
    public async Task Channel_share_is_relative_to_the_busiest_channel()
    {
        await Db(c =>
        {
            c.DiscordChannelDailyStats.AddRange(
                new DiscordChannelDailyStats { Date = Today, ChannelId = DiscordSeed.General, Messages = 1932 },
                new DiscordChannelDailyStats { Date = Today, ChannelId = DiscordSeed.StreamClips, Messages = 241 },
                new DiscordChannelDailyStats { Date = Today.AddDays(-1), ChannelId = DiscordSeed.StreamClips, Messages = 999 });
            return c.SaveChangesAsync();
        });
        await Db(c => c.Database.ExecuteSqlRawAsync($"UPDATE discord_channels SET voice_member_count = 7 WHERE channel_id = '{DiscordSeed.Lobby}'"));

        var groups = (await Get("/api/discord/channels")).EnumerateArray().ToList();

        var community = groups.Single(g => g.GetProperty("category").GetString() == "Community");
        var general = community.GetProperty("channels").EnumerateArray().Single(c => c.GetProperty("name").GetString() == "general");
        general.GetProperty("messagesToday").GetInt32().ShouldBe(1932);
        general.GetProperty("share").GetInt32().ShouldBe(100);
        var clips = community.GetProperty("channels").EnumerateArray().Single(c => c.GetProperty("name").GetString() == "stream-clips");
        clips.GetProperty("share").GetInt32().ShouldBe(12);
        var voice = groups.Single(g => g.GetProperty("voice").GetBoolean());
        voice.GetProperty("channels")[0].GetProperty("inVoice").GetInt32().ShouldBe(7);
    }

    [Fact]
    public async Task Recent_messages_name_the_channel()
    {
        _factory.Services.GetRequiredService<DiscordActivityTracker>()
            .Record(new MessageSeen(DiscordSeed.General, "m", "u", "NachtUil", false, [], "finale tonight", _factory.Clock.GetUtcNow()), Today);

        var recent = await Get("/api/discord/messages/recent");

        recent[0].GetProperty("author").GetString().ShouldBe("NachtUil");
        recent[0].GetProperty("channel").GetString().ShouldBe("general");
        recent[0].GetProperty("text").GetString().ShouldBe("finale tonight");
    }

    [Fact]
    public async Task Synced_badge_follows_the_subscriber_role_module()
    {
        var roles = await Get("/api/discord/roles");
        roles.EnumerateArray().Single(r => r.GetProperty("name").GetString() == "Twitch Subscriber").GetProperty("syncedWithTwitch").GetBoolean().ShouldBeTrue();
        roles[0].GetProperty("name").GetString().ShouldBe("Moderators"); // highest position first
        roles[0].GetProperty("color").GetString().ShouldBe("#38bdf8");

        (await _client.PatchAsJsonAsync(new Uri("/api/discord/bot/modules", UriKind.Relative), new { subscriberRoleSync = false })).StatusCode.ShouldBe(HttpStatusCode.OK);

        roles = await Get("/api/discord/roles");
        roles.EnumerateArray().Single(r => r.GetProperty("name").GetString() == "Twitch Subscriber").GetProperty("syncedWithTwitch").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Bot_card_shows_status_and_modules()
    {
        await _factory.Services.GetRequiredService<TroubleCouple.Infrastructure.Jobs.DiscordJobs>().EnsureBotAsync(CancellationToken.None);

        var bot = await Get("/api/discord/bot");

        bot.GetProperty("state").GetString().ShouldBe("online");
        bot.GetProperty("username").GetString().ShouldBe("TC Bot#4822");
        bot.GetProperty("latencyMs").GetInt32().ShouldBe(42);
        bot.GetProperty("modules").GetProperty("goLiveAlerts").GetBoolean().ShouldBeTrue();
        bot.GetProperty("modules").GetProperty("birthdayShoutouts").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Turning_on_birthday_shout_outs_is_refused()
    {
        var response = await _client.PatchAsJsonAsync(new Uri("/api/discord/bot/modules", UriKind.Relative), new { birthdayShoutouts = true });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty("birthdayShoutouts")[0].GetString().ShouldBe("Birthday shout-outs are coming later");
    }

    [Fact]
    public async Task Restart_reconnects_and_is_logged()
    {
        var jobs = _factory.Services.GetRequiredService<TroubleCouple.Infrastructure.Jobs.DiscordJobs>();
        await jobs.EnsureBotAsync(CancellationToken.None);

        (await _client.PostAsync(new Uri("/api/discord/bot/restart", UriKind.Relative), null)).StatusCode.ShouldBe(HttpStatusCode.Accepted);

        _factory.DiscordGateway.Stops.ShouldBe(1);
        _factory.DiscordGateway.Starts.ShouldBe(2);
        var logs = await Get("/api/discord/bot/logs?limit=5");
        logs[0].GetProperty("action").GetString().ShouldBe("discord.bot_restarted");
    }

    [Fact]
    public async Task Everything_explains_when_discord_is_not_connected()
    {
        await Db(c => c.Database.ExecuteSqlRawAsync("UPDATE integrations SET state = 'disconnected' WHERE provider = 'discord'"));

        foreach (var path in new[] { "/api/discord/server", "/api/discord/activity", "/api/discord/channels", "/api/discord/messages/recent", "/api/discord/roles", "/api/discord/bot" })
        {
            var response = await _client.GetAsync(new Uri(path, UriKind.Relative));
            response.StatusCode.ShouldBe(HttpStatusCode.Conflict, path);
            (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString().ShouldBe("Discord is not connected. Connect it in Settings.");
        }
    }
}
