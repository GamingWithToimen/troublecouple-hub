using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Discord;
using TroubleCouple.Domain.Discord;
using TroubleCouple.Infrastructure.Jobs;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Discord;

/// <summary>Message counts come from Discord's history too, so messages sent while the hub was off still count.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class DiscordHistoryTests(PostgresFixture db) : IAsyncLifetime
{
    private const string History = "GET discord.com/api/v10/channels/{0}/messages";

    // The test clock is 28 Nov 2026 13:50 UTC = 14:50 in Amsterdam; the workspace day starts at 27 Nov 23:00 UTC.
    private static readonly DateOnly Today = new(2026, 11, 28);
    private HubFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await DiscordSeed.ResetAsync(_factory);
        (await _factory.CreateSignedInClientAsync()).Dispose();
        await DiscordSeed.ConnectAsync(_factory);
        _factory.Services.GetRequiredService<DiscordActivityTracker>().TakeCounters();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private static string Messages(params string[] utcTimes) =>
        "[" + string.Join(",", utcTimes.Select((t, i) => $$"""{"id":"{{9000 - i}}","timestamp":"{{t}}"}""")) + "]";

    private void Channel(string channelId, HttpStatusCode status, string json) => _factory.Twitch.On(string.Format(History, channelId), status, json);

    /// <summary>The other channels answer empty (the stub answers in order, so call this after the test's own answers).</summary>
    private void QuietChannels(params string[] answered)
    {
        foreach (var id in new[] { DiscordSeed.LiveNow, DiscordSeed.General, DiscordSeed.StreamClips, DiscordSeed.StreamSchedule, DiscordSeed.ModLog, DiscordSeed.Lobby }.Except(answered))
        {
            Channel(id, HttpStatusCode.OK, "[]");
        }
    }

    private async Task RecountAsync(int days)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DiscordHistoryService>().RecountAsync(days, CancellationToken.None);
    }

    private Task<int> ChannelCount(string channelId, DateOnly day) =>
        Db(c => c.DiscordChannelDailyStats.Where(s => s.ChannelId == channelId && s.Date == day).Select(s => s.Messages).FirstOrDefaultAsync());

    private Task<int> DayCount(DateOnly day) => Db(c => c.DiscordDailyStats.Where(s => s.Date == day).Select(s => s.Messages).FirstOrDefaultAsync());

    [Fact]
    public async Task Recounting_today_replaces_the_counts_with_discords_history()
    {
        await Db(c =>
        {
            c.DiscordChannelDailyStats.Add(new DiscordChannelDailyStats { Date = Today, ChannelId = DiscordSeed.General, Messages = 1 });
            c.DiscordChannelDailyStats.Add(new DiscordChannelDailyStats { Date = Today, ChannelId = DiscordSeed.StreamClips, Messages = 4 });
            c.DiscordDailyStats.Add(new DiscordDailyStats { Date = Today, Messages = 5, MemberCount = 3184 });
            return c.SaveChangesAsync();
        });
        Channel(DiscordSeed.General, HttpStatusCode.OK, Messages("2026-11-28T13:00:00+00:00", "2026-11-28T09:00:00+00:00", "2026-11-27T23:30:00+00:00"));
        QuietChannels(DiscordSeed.General);

        await RecountAsync(1);

        // The first request starts at the workspace's midnight.
        var after = (ulong)(new DateTimeOffset(2026, 11, 27, 23, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds() - 1420070400000) << 22;
        _factory.Twitch.Calls.First(c => c.Route == string.Format(History, DiscordSeed.General)).Query.ShouldBe($"?after={after}&limit=100");
        (await ChannelCount(DiscordSeed.General, Today)).ShouldBe(3);
        (await ChannelCount(DiscordSeed.StreamClips, Today)).ShouldBe(0);
        (await DayCount(Today)).ShouldBe(3);
        (await Db(c => c.DiscordDailyStats.SingleAsync(s => s.Date == Today))).MemberCount.ShouldBe(3184);
    }

    [Fact]
    public async Task Recounting_fourteen_days_fills_the_days_the_hub_was_off()
    {
        Channel(DiscordSeed.General, HttpStatusCode.OK, Messages("2026-11-28T10:00:00+00:00", "2026-11-20T18:00:00+00:00", "2026-11-20T17:00:00+00:00"));
        Channel(DiscordSeed.Lobby, HttpStatusCode.OK, Messages("2026-11-20T22:59:00+00:00", "2026-11-20T23:01:00+00:00"));
        QuietChannels(DiscordSeed.General, DiscordSeed.Lobby);

        await RecountAsync(14);

        _factory.Twitch.Calls.First(c => c.Route == string.Format(History, DiscordSeed.General)).Query
            .ShouldBe($"?after={(ulong)(new DateTimeOffset(2026, 11, 14, 23, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds() - 1420070400000) << 22}&limit=100");
        (await ChannelCount(DiscordSeed.General, new DateOnly(2026, 11, 20))).ShouldBe(2);
        // 23:01 UTC is already the 21st in Amsterdam.
        (await ChannelCount(DiscordSeed.Lobby, new DateOnly(2026, 11, 20))).ShouldBe(1);
        (await ChannelCount(DiscordSeed.Lobby, new DateOnly(2026, 11, 21))).ShouldBe(1);
        (await DayCount(new DateOnly(2026, 11, 20))).ShouldBe(3);
        (await DayCount(Today)).ShouldBe(1);
        _factory.Twitch.Calls.ShouldNotContain(c => c.Route == string.Format(History, DiscordSeed.CommunityCategory));
    }

    [Fact]
    public async Task A_channel_the_bot_cannot_read_keeps_its_count()
    {
        await Db(c =>
        {
            c.DiscordChannelDailyStats.Add(new DiscordChannelDailyStats { Date = Today, ChannelId = DiscordSeed.ModLog, Messages = 7 });
            return c.SaveChangesAsync();
        });
        Channel(DiscordSeed.ModLog, HttpStatusCode.Forbidden, """{"message":"Missing Access","code":50001}""");
        Channel(DiscordSeed.General, HttpStatusCode.OK, Messages("2026-11-28T13:00:00+00:00"));
        QuietChannels(DiscordSeed.ModLog, DiscordSeed.General);

        await RecountAsync(1);

        (await ChannelCount(DiscordSeed.ModLog, Today)).ShouldBe(7);
        (await ChannelCount(DiscordSeed.General, Today)).ShouldBe(1);
        (await DayCount(Today)).ShouldBe(8);
        (await Db(c => c.Integrations.AsNoTracking().SingleAsync(i => i.Provider == Domain.Integrations.Providers.Discord))).State
            .ShouldBe(Domain.Integrations.IntegrationStates.Connected);
    }

    [Fact]
    public async Task Messages_counted_live_are_not_counted_twice()
    {
        var tracker = _factory.Services.GetRequiredService<DiscordActivityTracker>();
        var now = _factory.Clock.GetUtcNow();
        tracker.Record(new MessageSeen(DiscordSeed.General, "a", "u1", "pixelpanda_", false, [], "hi", now.AddMinutes(-1)), Today);
        tracker.Record(new MessageSeen(DiscordSeed.ModLog, "b", "u1", "pixelpanda_", false, [], "hi", now.AddMinutes(-1)), Today);
        Channel(DiscordSeed.General, HttpStatusCode.OK, Messages("2026-11-28T13:49:00+00:00", "2026-11-28T09:00:00+00:00"));
        Channel(DiscordSeed.ModLog, HttpStatusCode.Forbidden, """{"message":"Missing Permissions","code":50013}""");
        QuietChannels(DiscordSeed.General, DiscordSeed.ModLog);

        await RecountAsync(1);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<DiscordStatsService>().FlushAsync(CancellationToken.None);
        }

        (await ChannelCount(DiscordSeed.General, Today)).ShouldBe(2);
        // A channel Discord would not show keeps the live count instead of losing it.
        (await ChannelCount(DiscordSeed.ModLog, Today)).ShouldBe(1);
        (await DayCount(Today)).ShouldBe(3);
    }

    [Fact]
    public async Task A_channel_whose_history_the_bot_may_not_read_keeps_its_live_count()
    {
        // Discord answers 200 [] when TC Bot can see a channel but lacks Read Message History; that is not "no messages".
        _factory.DiscordGateway.NoHistory.Add(DiscordSeed.StreamClips);
        await Db(c =>
        {
            c.DiscordChannelDailyStats.Add(new DiscordChannelDailyStats { Date = Today, ChannelId = DiscordSeed.StreamClips, Messages = 4 });
            return c.SaveChangesAsync();
        });
        var tracker = _factory.Services.GetRequiredService<DiscordActivityTracker>();
        var now = _factory.Clock.GetUtcNow();
        tracker.Record(new MessageSeen(DiscordSeed.StreamClips, "a", "u1", "pixelpanda_", false, [], "hi", now.AddMinutes(-1)), Today);
        tracker.Record(new MessageSeen("thread-or-new-channel", "b", "u1", "pixelpanda_", false, [], "hi", now.AddMinutes(-1)), Today);
        QuietChannels();

        await RecountAsync(1);

        (await ChannelCount(DiscordSeed.StreamClips, Today)).ShouldBe(5);
        // A live count for a channel the hub does not know yet is kept, not dropped.
        (await ChannelCount("thread-or-new-channel", Today)).ShouldBe(1);
        (await DayCount(Today)).ShouldBe(6);
    }

    [Fact]
    public async Task The_bot_start_recounts_fourteen_days_and_the_refresh_recounts_today()
    {
        QuietChannels();
        var jobs = _factory.Services.GetRequiredService<DiscordJobs>();

        await jobs.EnsureBotAsync(CancellationToken.None);
        await jobs.StartupWork;
        var startQuery = _factory.Twitch.Calls.Last(c => c.Route == string.Format(History, DiscordSeed.General)).Query;
        await jobs.RefreshNowAsync(CancellationToken.None);
        var refreshQuery = _factory.Twitch.Calls.Last(c => c.Route == string.Format(History, DiscordSeed.General)).Query;

        startQuery.ShouldStartWith($"?after={(ulong)(new DateTimeOffset(2026, 11, 14, 23, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds() - 1420070400000) << 22}");
        refreshQuery.ShouldStartWith($"?after={(ulong)(new DateTimeOffset(2026, 11, 27, 23, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds() - 1420070400000) << 22}");
    }

    [Fact]
    public async Task A_channel_the_bot_just_got_access_to_gets_its_past_days_at_bot_start()
    {
        const string media = "1000000000000000099";
        _factory.Twitch.On("GET discord.com/api/v10/guilds/" + DiscordSeed.GuildId, HttpStatusCode.OK,
            """{"id":"4200000000000000001","name":"TroubleCouple Clubhouse","icon":null,"premium_tier":2,"premium_subscription_count":9,"approximate_member_count":3184,"approximate_presence_count":248}""");
        _factory.Twitch.On("GET discord.com/api/v10/guilds/" + DiscordSeed.GuildId + "/channels", HttpStatusCode.OK,
            $$"""[{"id":"{{DiscordSeed.General}}","type":0,"name":"general","position":2},{"id":"{{media}}","type":0,"name":"📸・media","position":3}]""");
        _factory.Twitch.On("GET discord.com/api/v10/guilds/" + DiscordSeed.GuildId + "/roles", HttpStatusCode.OK, "[]");
        Channel(media, HttpStatusCode.OK, Messages("2026-11-28T08:29:00+00:00", "2026-11-20T18:00:00+00:00"));
        QuietChannels(media);

        var jobs = _factory.Services.GetRequiredService<DiscordJobs>();
        await jobs.EnsureBotAsync(CancellationToken.None);
        await jobs.StartupWork;

        (await ChannelCount(media, new DateOnly(2026, 11, 20))).ShouldBe(1);
        (await ChannelCount(media, Today)).ShouldBe(1);
    }

    [Fact]
    public async Task A_failed_recount_keeps_the_live_counts()
    {
        var tracker = _factory.Services.GetRequiredService<DiscordActivityTracker>();
        tracker.Record(new MessageSeen(DiscordSeed.ModLog, "b", "u1", "pixelpanda_", false, [], "hi", _factory.Clock.GetUtcNow().AddMinutes(-1)), Today);
        // Not JSON: a failure the recount does not expect.
        Channel(DiscordSeed.LiveNow, HttpStatusCode.OK, "not json");
        QuietChannels(DiscordSeed.LiveNow);

        await Should.ThrowAsync<Exception>(() => RecountAsync(1));
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<DiscordStatsService>().FlushAsync(CancellationToken.None);
        }

        (await ChannelCount(DiscordSeed.ModLog, Today)).ShouldBe(1);
    }

    [Fact]
    public async Task Restart_returns_before_the_history_recount_finishes()
    {
        QuietChannels();
        var release = new TaskCompletionSource();
        _factory.Twitch.BeforeAnswer = route => route.EndsWith("/messages", StringComparison.Ordinal) ? release.Task : Task.CompletedTask;
        var jobs = _factory.Services.GetRequiredService<DiscordJobs>();

        try
        {
            var restart = jobs.RestartAsync(CancellationToken.None);
            (await Task.WhenAny(restart, Task.Delay(TimeSpan.FromSeconds(10)))).ShouldBe(restart);
            jobs.StartupWork.IsCompleted.ShouldBeFalse();
        }
        finally
        {
            release.SetResult();
        }

        await jobs.StartupWork;
    }

    [Fact]
    public async Task Recounts_never_run_at_the_same_time()
    {
        // Review M10: the 14-day startup recount and the 5-minute recount (and the counter flush) take turns.
        QuietChannels();
        var release = new TaskCompletionSource();
        var inFlight = 0;
        var most = 0;
        _factory.Twitch.BeforeAnswer = async route =>
        {
            if (!route.EndsWith("/messages", StringComparison.Ordinal))
            {
                return;
            }

            var now = Interlocked.Increment(ref inFlight);
            InterlockedMax(ref most, now);
            try
            {
                await release.Task;
            }
            finally
            {
                Interlocked.Decrement(ref inFlight);
            }
        };
        var jobs = _factory.Services.GetRequiredService<DiscordJobs>();

        await jobs.RestartAsync(CancellationToken.None); // starts the 14-day recount, now waiting on Discord
        var fiveMinute = jobs.RefreshNowAsync(CancellationToken.None);
        await Task.Delay(500);
        release.SetResult();
        await jobs.StartupWork;
        await fiveMinute;

        most.ShouldBe(1);

        static void InterlockedMax(ref int target, int value)
        {
            int seen;
            while ((seen = Volatile.Read(ref target)) < value && Interlocked.CompareExchange(ref target, value, seen) != seen)
            {
            }
        }
    }
}
