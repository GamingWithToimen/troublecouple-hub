using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Domain.Discord;
using TroubleCouple.Infrastructure.Outbox;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Discord;

/// <summary>"Post a Discord announcement" (prototype announce modal, api.md §9).</summary>
[Collection(DatabaseCollection.Name)]
public sealed class AnnouncementTests(PostgresFixture db) : IAsyncLifetime
{
    private const string Post = "POST discord.com/api/v10/channels/" + DiscordSeed.General + "/messages";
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

    private Task<int> Run() => _factory.Services.GetRequiredService<OutboxProcessor>().RunOnceAsync(CancellationToken.None);

    private async Task<HttpResponseMessage> Announce(object body, string? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/discord/announcements") { Content = JsonContent.Create(body) };
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return await _client.SendAsync(request);
    }

    private static object Body(string message = "Tonight at 20:00: the It Takes Two finale!", string mention = "role:" + DiscordSeed.StreamPings, bool? confirmEveryone = null) =>
        new { channelId = DiscordSeed.General, mention, message, confirmEveryone };

    private static async Task<string> Error(HttpResponseMessage r, string field) =>
        (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").GetProperty(field)[0].GetString()!;

    [Fact]
    public async Task An_announcement_is_posted_through_the_outbox()
    {
        var response = await Announce(Body());

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("status").GetString().ShouldBe("pending");
        json.GetProperty("channel").GetString().ShouldBe("#general");

        _factory.Twitch.On(Post, HttpStatusCode.OK, """{"id":"5551"}""");
        await Run();

        var body = JsonDocument.Parse(_factory.Twitch.Calls.Single(c => c.Route == Post).Body!).RootElement;
        body.GetProperty("content").GetString().ShouldBe($"<@&{DiscordSeed.StreamPings}>");
        body.GetProperty("embeds")[0].GetProperty("description").GetString().ShouldBe("Tonight at 20:00: the It Takes Two finale!");
        var row = await Db(c => c.DiscordAnnouncements.AsNoTracking().SingleAsync());
        row.Status.ShouldBe(DiscordAnnouncementStatuses.Posted);
        row.DiscordMessageId.ShouldBe("5551");
    }

    [Fact]
    public async Task Everyone_needs_confirmation()
    {
        var refused = await Announce(Body(mention: "everyone"));
        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Error(refused, "confirmEveryone")).ShouldBe("Confirm that you want to notify everyone in the server.");

        (await Announce(Body(mention: "everyone", confirmEveryone: true))).StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task An_empty_message_is_refused()
    {
        var refused = await Announce(Body(message: "   "));

        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Error(refused, "message")).ShouldBe("Write a message first");
    }

    [Fact]
    public async Task An_unknown_channel_is_refused()
    {
        var refused = await Announce(new { channelId = "123", mention = "none", message = "Hi" });

        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Error(refused, "channelId")).ShouldBe("Pick a channel");
    }

    [Fact]
    public async Task The_same_idempotency_key_posts_once()
    {
        var first = await Announce(Body(), key: "modal-1");
        var second = await Announce(Body(), key: "modal-1");

        second.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await second.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()
            .ShouldBe((await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString());
        (await Db(c => c.DiscordAnnouncements.CountAsync())).ShouldBe(1);
        (await Db(c => c.OutboxMessages.CountAsync())).ShouldBe(1);
    }

    [Fact]
    public async Task More_than_ten_posts_a_minute_are_rate_limited()
    {
        for (var i = 0; i < 10; i++)
        {
            (await Announce(Body(message: $"Post {i}"))).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        }

        var limited = await Announce(Body(message: "Post 11"));

        limited.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        limited.Headers.RetryAfter.ShouldNotBeNull();
        (await limited.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString().ShouldBe("That is a lot of posts. Wait a minute and try again.");
    }

    [Fact]
    public async Task A_failed_announcement_is_marked_and_logged()
    {
        await Announce(Body());
        _factory.Twitch.On(Post, HttpStatusCode.Forbidden, """{"message":"Missing Permissions","code":50013}""");

        await Run();

        var row = await Db(c => c.DiscordAnnouncements.AsNoTracking().SingleAsync());
        row.Status.ShouldBe(DiscordAnnouncementStatuses.Failed);
        row.Error.ShouldBe("TC Bot is missing a permission for this: Missing Permissions");
        (await Db(c => c.AuditLog.CountAsync(a => a.Action == "discord.announcement_failed"))).ShouldBe(1);
    }
}
