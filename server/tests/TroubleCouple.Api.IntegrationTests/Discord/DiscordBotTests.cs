using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Discord;
using TroubleCouple.Infrastructure.Jobs;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Discord;

/// <summary>TC Bot on the gateway: counters, caps filter (D11), raid lock, welcome (D13), lifecycle.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class DiscordBotTests(PostgresFixture db) : IAsyncLifetime
{
    private const string DeleteMessage = "DELETE discord.com/api/v10/channels/" + DiscordSeed.General + "/messages/m1";
    private const string Incident = "PUT discord.com/api/v10/guilds/" + DiscordSeed.GuildId + "/incident-actions";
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

    private Task Sql(string sql) => Db(c => c.Database.ExecuteSqlRawAsync(sql));

    private async Task Handle(DiscordGatewayEvent e)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DiscordEventHandler>().HandleAsync(e, CancellationToken.None);
    }

    private DateTimeOffset Now => _factory.Clock.GetUtcNow();

    private MessageSeen Shout(string text, params string[] roles) => new(DiscordSeed.General, "m1", "u1", "toxic_tony99", false, roles, text, Now);

    [Fact]
    public async Task Caps_filter_deletes_shouting_but_spares_mods_and_short_messages()
    {
        await Sql("UPDATE discord_moderation_settings SET caps_filter = true");
        _factory.Twitch.On(DeleteMessage, HttpStatusCode.NoContent, "");

        await Handle(Shout("WHO TURNED OFF THE LIGHTS"));
        await Handle(Shout("OK LOL"));
        await Handle(Shout("WHO TURNED OFF THE LIGHTS", DiscordSeed.Moderators));

        _factory.Twitch.Calls.Count(c => c.Route == DeleteMessage).ShouldBe(1);
        var audit = await Db(c => c.AuditLog.AsNoTracking().SingleAsync(a => a.Action == "discord.caps_deleted"));
        audit.DetailsJson!.ShouldNotContain("LIGHTS");
        // The deleted message leaves "Recent messages"; the moderator's stays.
        _factory.Services.GetRequiredService<DiscordActivityTracker>().Recent.Count(m => m.Text == "WHO TURNED OFF THE LIGHTS").ShouldBe(1);
    }

    [Fact]
    public async Task Caps_filter_does_nothing_while_it_is_off()
    {
        await Handle(Shout("WHO TURNED OFF THE LIGHTS"));

        _factory.Twitch.Calls.ShouldNotContain(c => c.Route == DeleteMessage);
    }

    [Fact]
    public async Task More_than_30_joins_in_a_minute_pause_invites_once()
    {
        await Sql("UPDATE discord_moderation_settings SET raid_protection = true");
        _factory.Twitch.On(Incident, HttpStatusCode.OK, "{}");

        for (var i = 0; i < 35; i++)
        {
            await Handle(new MemberJoined($"u{i}", $"bot_{i}", Now));
        }

        _factory.Twitch.Calls.Count(c => c.Route == Incident).ShouldBe(1);
        _factory.Twitch.Calls.Single(c => c.Route == Incident).Body!.ShouldContain("2026-11-28T14:00:00");
        (await Db(c => c.AuditLog.CountAsync(a => a.Action == "discord.raid_locked"))).ShouldBe(1);
        var posts = (await Db(c => c.OutboxMessages.AsNoTracking().Where(m => m.Type == DiscordPosts.Type).ToListAsync())).Select(DiscordPosts.Read).ToList();
        posts.Single(p => p.Content.StartsWith("Raid protection", StringComparison.Ordinal)).ChannelId.ShouldBe(DiscordSeed.ModLog);
    }

    [Fact]
    public async Task Welcome_posts_only_when_the_module_is_on()
    {
        await Sql($"UPDATE discord_notification_settings SET welcome_channel_id = '{DiscordSeed.General}'; UPDATE discord_bot_modules SET welcome_messages = false");
        await Handle(new MemberJoined("555", "zoe_plays", Now));
        (await Db(c => c.OutboxMessages.CountAsync())).ShouldBe(0);

        await Sql("UPDATE discord_bot_modules SET welcome_messages = true");
        await Handle(new MemberJoined("556", "kaasbaas", Now));

        var post = DiscordPosts.Read(await Db(c => c.OutboxMessages.AsNoTracking().SingleAsync()));
        post.ChannelId.ShouldBe(DiscordSeed.General);
        post.Content.ShouldBe("Welcome <@556> to the Clubhouse! Say hi in #general 💜");
    }

    [Fact]
    public async Task Messages_are_counted_per_channel_and_day()
    {
        // 23:59 and 00:01 in Amsterdam (UTC+1).
        await Handle(new MessageSeen(DiscordSeed.General, "a", "u1", "NachtUil", false, [], "late", new DateTimeOffset(2026, 11, 28, 22, 59, 0, TimeSpan.Zero)));
        await Handle(new MessageSeen(DiscordSeed.General, "b", "u1", "NachtUil", false, [], "early", new DateTimeOffset(2026, 11, 28, 23, 1, 0, TimeSpan.Zero)));
        await Handle(new MemberLeft("u7", new DateTimeOffset(2026, 11, 28, 23, 2, 0, TimeSpan.Zero)));

        await _factory.Services.GetRequiredService<DiscordStatsService>().FlushAsync(CancellationToken.None);

        var days = await Db(c => c.DiscordChannelDailyStats.AsNoTracking().OrderBy(s => s.Date).ToListAsync());
        days.Select(d => (d.Date, d.Messages)).ShouldBe([(new DateOnly(2026, 11, 28), 1), (new DateOnly(2026, 11, 29), 1)]);
        (await Db(c => c.DiscordDailyStats.AsNoTracking().SingleAsync(d => d.Date == new DateOnly(2026, 11, 29)))).Leaves.ShouldBe(1);

        // A second flush adds to the same rows.
        await Handle(new MessageSeen(DiscordSeed.General, "c", "u1", "NachtUil", false, [], "again", new DateTimeOffset(2026, 11, 28, 23, 3, 0, TimeSpan.Zero)));
        await _factory.Services.GetRequiredService<DiscordStatsService>().FlushAsync(CancellationToken.None);
        (await Db(c => c.DiscordChannelDailyStats.AsNoTracking().SingleAsync(d => d.Date == new DateOnly(2026, 11, 29)))).Messages.ShouldBe(2);
    }

    [Fact]
    public async Task Recent_messages_are_not_stored_in_the_database()
    {
        await Handle(new MessageSeen(DiscordSeed.General, "a", "u1", "NachtUil", false, [], "reminder: finale tonight", Now));

        _factory.Services.GetRequiredService<DiscordActivityTracker>().Recent[0].Text.ShouldBe("reminder: finale tonight");
        var textColumns = await Db(c => c.Database.SqlQueryRaw<string>(
            "SELECT table_name || '.' || column_name AS \"Value\" FROM information_schema.columns WHERE table_name IN ('discord_daily_stats','discord_channel_daily_stats','discord_channels','discord_guild','discord_roles') AND data_type IN ('text','character varying') AND column_name IN ('content','text','message','body')").ToListAsync());
        textColumns.ShouldBeEmpty();
    }

    [Fact]
    public async Task Gateway_events_reach_the_tracker()
    {
        var jobs = _factory.Services.GetRequiredService<DiscordJobs>();
        await jobs.EnsureBotAsync(CancellationToken.None);

        await _factory.DiscordGateway.RaiseAsync(new MessageSeen(DiscordSeed.General, "z", "u2", "LunaByte", false, [], "9 months!!", Now));

        _factory.Services.GetRequiredService<DiscordActivityTracker>().Recent[0].Author.ShouldBe("LunaByte");
    }

    [Fact]
    public async Task Bot_starts_when_connected_and_stops_when_disconnected()
    {
        var jobs = _factory.Services.GetRequiredService<DiscordJobs>();

        await jobs.EnsureBotAsync(CancellationToken.None);
        _factory.DiscordGateway.StartedWith.ShouldBe("test-bot");
        await jobs.EnsureBotAsync(CancellationToken.None);
        _factory.DiscordGateway.Starts.ShouldBe(1);

        await Sql("UPDATE integrations SET state = 'disconnected' WHERE provider = 'discord'");
        await jobs.EnsureBotAsync(CancellationToken.None);
        _factory.DiscordGateway.StartedWith.ShouldBeNull();
    }

    [Fact]
    public async Task Bot_idles_when_discord_is_not_configured()
    {
        await using var bare = new HubFactory(db.ConnectionString, new Dictionary<string, string> { ["Discord:BotToken"] = "" });
        _ = bare.Server;

        await bare.Services.GetRequiredService<DiscordJobs>().EnsureBotAsync(CancellationToken.None);

        bare.DiscordGateway.Starts.ShouldBe(0);
    }
}
