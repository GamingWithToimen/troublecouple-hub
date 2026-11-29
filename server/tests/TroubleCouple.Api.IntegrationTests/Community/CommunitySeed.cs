using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TroubleCouple.Api.IntegrationTests.Discord;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Community;

/// <summary>A signed-in hub with empty community tables; Discord is connected only when a test asks.</summary>
public static class CommunitySeed
{
    public const string Truncate = "TRUNCATE community_events, activity_events, moderation_actions, moderation_queue_items, member_notes, community_members CASCADE";

    public const string Followers = "GET api.twitch.tv/helix/channels/followers";
    public const string Subscriptions = "GET api.twitch.tv/helix/subscriptions";
    public const string Vips = "GET api.twitch.tv/helix/channels/vips";
    public const string Moderators = "GET api.twitch.tv/helix/moderation/moderators";
    public const string Banned = "GET api.twitch.tv/helix/moderation/banned";
    public const string Chatters = "GET api.twitch.tv/helix/chat/chatters";
    public const string DiscordMembers = "GET discord.com/api/v10/guilds/" + DiscordSeed.GuildId + "/members";

    public static async Task ResetAsync(HubFactory factory, bool discord = false)
    {
        _ = factory.Server;
        await DiscordSeed.ResetAsync(factory);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.ExecuteSqlRawAsync(Truncate);
        }

        (await factory.CreateSignedInClientAsync()).Dispose();
        if (discord)
        {
            await DiscordSeed.ConnectAsync(factory);
        }
    }

    /// <summary>Every Twitch list answers empty unless the test queued an answer first.</summary>
    public static void EmptyLists(HubFactory factory, params string[] answered)
    {
        foreach (var route in new[] { Followers, Subscriptions, Vips, Moderators, Banned }.Except(answered))
        {
            factory.Twitch.On(route, System.Net.HttpStatusCode.OK, """{"data":[],"pagination":{}}""");
        }
    }

    public static string Users(params (string Id, string Login)[] users) =>
        "{\"data\":[" + string.Join(",", users.Select(u => $$"""{"user_id":"{{u.Id}}","user_login":"{{u.Login}}","user_name":"{{u.Login}}","followed_at":"2025-03-01T10:00:00Z","tier":"1000","expires_at":"","created_at":"2026-11-20T10:00:00Z"}"""))
        + "],\"pagination\":{}}";
}
