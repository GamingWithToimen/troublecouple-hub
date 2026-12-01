using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Application.Clips;
using TroubleCouple.Application.Discord;
using TroubleCouple.Application.Live;
using TroubleCouple.Domain.Clips;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Infrastructure.Outbox;
using TroubleCouple.Infrastructure.Persistence;
using TroubleCouple.Infrastructure.Twitch;

namespace TroubleCouple.Api.IntegrationTests.Discord;

/// <summary>Stream notifications, go-live, raid, the schedule post and the clip feed (api.md §9, integrations.md §2.4).</summary>
[Collection(DatabaseCollection.Name)]
public sealed class DiscordNotificationTests(PostgresFixture db) : IAsyncLifetime
{
    private const string Streams = "GET api.twitch.tv/helix/streams";
    private const string PostLive = "POST discord.com/api/v10/channels/" + DiscordSeed.LiveNow + "/messages";
    private const string PostLog = "POST discord.com/api/v10/channels/" + DiscordSeed.ModLog + "/messages";
    private const string PostClips = "POST discord.com/api/v10/channels/" + DiscordSeed.StreamClips + "/messages";
    private const string PostSchedule = "POST discord.com/api/v10/channels/" + DiscordSeed.StreamSchedule + "/messages";
    private const string EditSchedule = "PATCH discord.com/api/v10/channels/" + DiscordSeed.StreamSchedule + "/messages/sched-1";
    private const string LiveJson = """{"data":[{"id":"40000011","title":"It Takes Two finale","game_id":"1234","game_name":"It Takes Two","started_at":"2026-11-28T14:03:00Z","viewer_count":120}]}""";
    private HubFactory _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString, new Dictionary<string, string> { ["Media:MaxUploadBytes"] = "60000000" });
        _ = _factory.Server;
        await DiscordSeed.ResetAsync(_factory);
        _client = await _factory.CreateSignedInClientAsync();
        await DiscordSeed.ConnectAsync(_factory);
        _factory.Services.GetRequiredService<LiveTracker>().SetOffline();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        if (Directory.Exists(_factory.MediaRoot))
        {
            Directory.Delete(_factory.MediaRoot, recursive: true);
        }
    }

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task Sql(string sql) => Db(c => c.Database.ExecuteSqlRawAsync(sql));

    private Task<int> Run() => _factory.Services.GetRequiredService<OutboxProcessor>().RunOnceAsync(CancellationToken.None);

    private async Task<List<DiscordPostPayload>> Posts() =>
        [.. (await Db(c => c.OutboxMessages.AsNoTracking().Where(m => m.Type == DiscordPosts.Type).OrderBy(m => m.CreatedAt).ToListAsync())).Select(DiscordPosts.Read)];

    private async Task GoLiveAsync()
    {
        _factory.Twitch.On(Streams, HttpStatusCode.OK, LiveJson).On("GET api.twitch.tv/helix/games", HttpStatusCode.OK, """{"data":[{"id":"1234","name":"It Takes Two","box_art_url":"x"}]}""");
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<LiveStreamService>().OnlineAsync("40000011", new DateTimeOffset(2026, 11, 28, 14, 3, 0, TimeSpan.Zero), CancellationToken.None);
    }

    private Task<Guid> PlanStream(bool alert, DateTimeOffset at, string title = "It Takes Two finale") => Db(async c =>
    {
        var category = await c.Categories.FirstOrDefaultAsync(x => x.TwitchCategoryId == "1234") ?? Category.Create("1234", "It Takes Two", "", _factory.Clock.GetUtcNow());
        if (c.Entry(category).State == EntityState.Detached)
        {
            c.Categories.Add(category);
        }

        var s = Broadcast.Create(new BroadcastDetails(title, category.Id, at, 180, "", [], alert), BroadcastStatuses.Scheduled, await c.Users.Select(u => u.Id).SingleAsync(), _factory.Clock.GetUtcNow());
        c.Streams.Add(s);
        await c.SaveChangesAsync();
        return s.Id;
    });

    [Fact]
    public async Task Going_live_posts_the_template_in_the_go_live_channel_with_the_mention()
    {
        await GoLiveAsync();
        _factory.Twitch.On(PostLive, HttpStatusCode.OK, """{"id":"9001"}""");
        await Run();

        var call = _factory.Twitch.Calls.Single(c => c.Route == PostLive);
        var body = JsonDocument.Parse(call.Body!).RootElement;
        body.GetProperty("content").GetString().ShouldBe($"Hey <@&{DiscordSeed.StreamPings}>! TroubleCouple is live: **It Takes Two finale** (It Takes Two). Come hang out 💜");
        body.GetProperty("allowed_mentions").GetProperty("roles")[0].GetString().ShouldBe(DiscordSeed.StreamPings);
        body.GetProperty("allowed_mentions").GetProperty("parse").GetArrayLength().ShouldBe(0);
        var embed = body.GetProperty("embeds")[0];
        embed.GetProperty("title").GetString().ShouldBe("It Takes Two finale");
        embed.GetProperty("url").GetString().ShouldBe("https://twitch.tv/troublecouple");
        // The start time busts Discord's image cache (review M10).
        embed.GetProperty("image").GetProperty("url").GetString().ShouldBe("https://static-cdn.jtvnw.net/previews-ttv/live_user_troublecouple-1280x720.jpg?t=1795874580");
    }

    [Fact]
    public async Task Going_live_twice_posts_one_alert()
    {
        await GoLiveAsync();
        await GoLiveAsync();

        (await Posts()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_stream_planned_without_the_alert_posts_nothing()
    {
        await PlanStream(alert: false, at: new DateTimeOffset(2026, 11, 28, 14, 0, 0, TimeSpan.Zero));

        await GoLiveAsync();

        (await Posts()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_deleted_channel_skips_the_alert_and_says_why()
    {
        await Sql("UPDATE discord_notification_settings SET go_live_channel_id = NULL");

        await GoLiveAsync();

        (await Posts()).ShouldBeEmpty();
        var skipped = await Db(c => c.AuditLog.AsNoTracking().SingleAsync(a => a.Action == "discord.alert_skipped"));
        skipped.DetailsJson!.ShouldContain("No go-live channel is set");
    }

    [Fact]
    public async Task Typed_everyone_in_a_template_does_not_ping()
    {
        (await _client.PutAsJsonAsync(new Uri("/api/discord/notifications", UriKind.Relative), new
        {
            onGoLive = true,
            onScheduleChange = true,
            onClipViews = true,
            onRaid = false,
            goLiveChannelId = DiscordSeed.LiveNow,
            mention = "none",
            template = "@everyone {title}",
            welcomeTemplate = "Welcome {member}",
        })).StatusCode.ShouldBe(HttpStatusCode.OK);
        await GoLiveAsync();
        _factory.Twitch.On(PostLive, HttpStatusCode.OK, """{"id":"9002"}""");
        await Run();

        var body = JsonDocument.Parse(_factory.Twitch.Calls.Single(c => c.Route == PostLive).Body!).RootElement;
        body.GetProperty("content").GetString().ShouldBe("@everyone It Takes Two finale");
        body.GetProperty("allowed_mentions").GetProperty("parse").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Unknown_template_variables_are_refused_on_save()
    {
        var response = await _client.PutAsJsonAsync(new Uri("/api/discord/notifications", UriKind.Relative), new
        {
            onGoLive = true,
            onScheduleChange = true,
            onClipViews = true,
            onRaid = false,
            goLiveChannelId = DiscordSeed.LiveNow,
            mention = "none",
            template = "Live with {viewers}",
            welcomeTemplate = "Welcome {member}",
        });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty("template")[0].GetString()
            .ShouldBe("Unknown variable {viewers}. Use {streamer}, {title}, {game}, {role} or {link}.");
    }

    [Fact]
    public async Task Notification_settings_list_the_channels_and_roles()
    {
        var settings = await _client.GetFromJsonAsync<JsonElement>(new Uri("/api/discord/notifications", UriKind.Relative));

        settings.GetProperty("goLiveChannelId").GetString().ShouldBe(DiscordSeed.LiveNow);
        settings.GetProperty("mention").GetString().ShouldBe("role:" + DiscordSeed.StreamPings);
        settings.GetProperty("channels").EnumerateArray().Select(c => c.GetProperty("name").GetString()).ShouldNotContain("Lobby"); // voice
        settings.GetProperty("channels").EnumerateArray().Select(c => c.GetProperty("name").GetString()).ShouldContain("live-now");
        settings.GetProperty("roles").EnumerateArray().Select(r => r.GetProperty("name").GetString()).ShouldContain("Stream Pings");
    }

    [Fact]
    public async Task Notification_settings_name_the_session_channel()
    {
        await Db(async c =>
        {
            (await c.DiscordNotificationSettings.SingleAsync()).FillChannels(null, null, null, null, null, DiscordSeed.General);
            return await c.SaveChangesAsync();
        });

        var settings = await _client.GetFromJsonAsync<JsonElement>(new Uri("/api/discord/notifications", UriKind.Relative));

        settings.GetProperty("sessionChannelId").GetString().ShouldBe(DiscordSeed.General);
    }

    [Fact]
    public async Task Send_test_posts_the_unsaved_template_in_mod_log()
    {
        var response = await _client.PostAsJsonAsync(new Uri("/api/discord/notifications/test", UriKind.Relative), new { template = "Test for {streamer}: {title}" });

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("channel").GetString().ShouldBe("#mod-log");
        var post = (await Posts()).Single();
        post.ChannelId.ShouldBe(DiscordSeed.ModLog);
        post.Content.ShouldBe("Test for TroubleCouple: Test stream");
    }

    [Fact]
    public async Task Raid_alert_posts_only_when_enabled()
    {
        var eventSub = _factory.Services.GetRequiredService<TwitchEventSubService>();
        string Raid(string id) =>
            "{\"metadata\":{\"message_id\":\"" + id + "\",\"message_type\":\"notification\",\"subscription_type\":\"channel.raid\"},\"payload\":{\"subscription\":{\"type\":\"channel.raid\"},\"event\":" +
            "{\"from_broadcaster_user_id\":\"" + HubFactory.OwnerTwitchUserId + "\",\"to_broadcaster_user_name\":\"PixelPanda\",\"to_broadcaster_user_login\":\"pixelpanda_\",\"viewers\":236}}}";

        await eventSub.HandleMessageAsync(Raid("r1"), CancellationToken.None);
        (await Posts()).ShouldBeEmpty();

        await Sql("UPDATE discord_notification_settings SET on_raid = true");
        await eventSub.HandleMessageAsync(Raid("r2"), CancellationToken.None);

        var post = (await Posts()).Single();
        post.ChannelId.ShouldBe(DiscordSeed.LiveNow);
        post.Embed!.Title.ShouldBe("We're raiding PixelPanda with 236 viewers 💜");
        post.Embed.Url.ShouldBe("https://twitch.tv/pixelpanda_");
    }

    [Fact]
    public async Task Schedule_changes_edit_the_one_schedule_message()
    {
        await PlanStream(alert: true, at: new DateTimeOffset(2026, 11, 29, 19, 0, 0, TimeSpan.Zero), "Lethal Company with chat");
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await DiscordSchedule.QueueAsync(db, _factory.Clock.GetUtcNow(), CancellationToken.None);
            await DiscordSchedule.QueueAsync(db, _factory.Clock.GetUtcNow(), CancellationToken.None); // deduped while pending
            await db.SaveChangesAsync();
        }

        (await Db(c => c.OutboxMessages.CountAsync(m => m.Type == DiscordSchedule.Type))).ShouldBe(1);
        _factory.Twitch.On(PostSchedule, HttpStatusCode.OK, """{"id":"sched-1"}""").On(EditSchedule, HttpStatusCode.OK, """{"id":"sched-1"}""");
        _factory.Clock.Advance(TimeSpan.FromSeconds(10));
        await Run();

        var first = JsonDocument.Parse(_factory.Twitch.Calls.Single(c => c.Route == PostSchedule).Body!).RootElement.GetProperty("embeds")[0].GetProperty("description").GetString();
        first!.ShouldContain("**Sun 29 Nov** · 20:00 · Lethal Company with chat (It Takes Two)");

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await DiscordSchedule.QueueAsync(db, _factory.Clock.GetUtcNow(), CancellationToken.None);
            await db.SaveChangesAsync();
        }

        _factory.Clock.Advance(TimeSpan.FromSeconds(10));
        await Run();

        _factory.Twitch.Calls.Count(c => c.Route == PostSchedule).ShouldBe(1);
        _factory.Twitch.Calls.Count(c => c.Route == EditSchedule).ShouldBe(1);
    }

    [Fact]
    public async Task Creating_a_stream_queues_the_schedule_post()
    {
        await PlanStream(alert: true, at: new DateTimeOffset(2026, 11, 30, 19, 0, 0, TimeSpan.Zero));
        var category = await Db(c => c.Categories.Select(x => x.Id).FirstAsync());

        var response = await _client.PostAsJsonAsync(new Uri("/api/streams", UriKind.Relative), new
        {
            title = "Minecraft build night",
            categoryId = category,
            date = "2026-12-01",
            time = "20:00",
            durationMin = 180,
            status = "scheduled",
            tags = Array.Empty<string>(),
            postDiscordAlert = true,
        });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await Db(c => c.OutboxMessages.CountAsync(m => m.Type == DiscordSchedule.Type))).ShouldBe(1);
    }

    private Task<Guid> AddClip(string kind = ClipKinds.Clip, int views = 10) => Db(async c =>
    {
        var clip = kind == ClipKinds.Upload
            ? Clip.FromUpload("Cake fail", "Tijme", 28, _factory.Clock.GetUtcNow())
            : Clip.FromTwitch(kind, "Slug" + Guid.NewGuid().ToString("N")[..6], "Quota or divorce", null, "Lethal Company", "pixelpanda_", _factory.Clock.GetUtcNow().AddHours(-2), 28, views,
                "https://clips.test/thumb.jpg", "https://clips.twitch.tv/QuotaOrDivorce", null, null, _factory.Clock.GetUtcNow());
        c.Clips.Add(clip);
        await c.SaveChangesAsync();
        return clip.Id;
    });

    [Fact]
    public async Task Publishing_a_clip_posts_it_once_to_the_clip_feed()
    {
        var id = await AddClip();

        await _client.PatchAsJsonAsync(new Uri($"/api/clips/{id}", UriKind.Relative), new { status = "published" });
        await _client.PatchAsJsonAsync(new Uri($"/api/clips/{id}", UriKind.Relative), new { status = "draft" });
        await _client.PatchAsJsonAsync(new Uri($"/api/clips/{id}", UriKind.Relative), new { status = "published" });

        var post = (await Posts()).Single();
        post.ChannelId.ShouldBe(DiscordSeed.StreamClips);
        post.Embed!.Title.ShouldBe("Quota or divorce");
        post.Embed.Description.ShouldBe("Clipped by pixelpanda_");
        post.Embed.Url.ShouldBe("https://clips.twitch.tv/QuotaOrDivorce");
    }

    [Fact]
    public async Task A_clip_passing_1000_views_is_announced_once()
    {
        var id = await AddClip(views: 900);
        // Only clips the team published are announced (review C1).
        await Sql($"UPDATE clips SET hub_status = 'published' WHERE id = '{id}'");
        var slug = await Db(c => c.Clips.Where(x => x.Id == id).Select(x => x.TwitchId).SingleAsync());
        string Clips(int views) => "{\"data\":[{\"id\":\"" + slug + "\",\"url\":\"https://clips.twitch.tv/QuotaOrDivorce\",\"creator_name\":\"pixelpanda_\",\"title\":\"Quota or divorce\",\"view_count\":" + views + ",\"created_at\":\"2026-11-28T11:50:00Z\",\"thumbnail_url\":\"https://clips.test/thumb.jpg\",\"duration\":28}]}";
        _factory.Twitch.On("GET api.twitch.tv/helix/clips", HttpStatusCode.OK, Clips(1040)).On("GET api.twitch.tv/helix/clips", HttpStatusCode.OK, Clips(1100));

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var sync = scope.ServiceProvider.GetRequiredService<ClipSyncService>();
            await sync.RefreshViewsAsync(false, CancellationToken.None);
            await sync.RefreshViewsAsync(false, CancellationToken.None);
        }

        var post = (await Posts()).Single();
        post.ChannelId.ShouldBe(DiscordSeed.StreamClips);
        post.Content.ShouldBe("🎉 **Quota or divorce** by pixelpanda_ just passed 1,000 views!");
    }

    [Fact]
    public async Task Sharing_an_upload_attaches_the_file_or_explains_the_limit()
    {
        var id = await AddClip(ClipKinds.Upload);
        Directory.CreateDirectory(_factory.MediaRoot);
        await File.WriteAllBytesAsync(Path.Combine(_factory.MediaRoot, $"{id:N}.mp4"), new byte[2048]);

        (await _client.PostAsync(new Uri($"/api/clips/{id}/share", UriKind.Relative), null)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var post = (await Posts()).Single();
        post.AttachClipId.ShouldBe(id);
        _factory.Twitch.On(PostClips, HttpStatusCode.OK, """{"id":"9100"}""");
        await Run();
        _factory.Twitch.Calls.Single(c => c.Route == PostClips).Body!.ShouldContain("filename=\"Cake fail.mp4\"");

        // Boost level 2 allows 50 MB; this file is 51 MB.
        await File.WriteAllBytesAsync(Path.Combine(_factory.MediaRoot, $"{id:N}.mp4"), new byte[51 * 1024 * 1024]);
        var tooBig = await _client.PostAsync(new Uri($"/api/clips/{id}/share", UriKind.Relative), null);
        tooBig.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await tooBig.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString().ShouldBe("This file is larger than Discord allows for the server (50 MB). Share a shorter clip.");
    }

    [Fact]
    public async Task Sharing_a_twitch_clip_posts_its_link_even_as_a_draft()
    {
        var id = await AddClip();

        (await _client.PostAsync(new Uri($"/api/clips/{id}/share", UriKind.Relative), null)).StatusCode.ShouldBe(HttpStatusCode.Accepted);

        (await Posts()).Single().Embed!.Url.ShouldBe("https://clips.twitch.tv/QuotaOrDivorce");
    }
}
