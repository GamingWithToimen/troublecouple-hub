using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Api.IntegrationTests.Discord;
using TroubleCouple.Application.Community;
using TroubleCouple.Domain.Community;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Community;

[Collection(DatabaseCollection.Name)]
public sealed class CommunitySyncTests(PostgresFixture db) : IAsyncLifetime
{
    private HubFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        await CommunitySeed.ResetAsync(_factory);
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<CommunitySyncResult> SyncAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<CommunitySyncService>().SyncAsync(CancellationToken.None);
    }

    private Task<List<CommunityMember>> Members() => Db(c => c.CommunityMembers.AsNoTracking().OrderBy(m => m.TwitchLogin).ToListAsync());

    [Fact]
    public async Task Sync_builds_members_from_followers_subs_vips_mods_and_bans()
    {
        _factory.Twitch.On(CommunitySeed.Followers, HttpStatusCode.OK, CommunitySeed.Users(("1", "pixelpanda_"), ("2", "nightowl")));
        _factory.Twitch.On(CommunitySeed.Subscriptions, HttpStatusCode.OK, CommunitySeed.Users(("1", "pixelpanda_"), (HubFactory.OwnerTwitchUserId, "troublecouple")));
        _factory.Twitch.On(CommunitySeed.Vips, HttpStatusCode.OK, CommunitySeed.Users(("3", "vip_vicky")));
        _factory.Twitch.On(CommunitySeed.Moderators, HttpStatusCode.OK, CommunitySeed.Users(("4", "modmike")));
        _factory.Twitch.On(CommunitySeed.Banned, HttpStatusCode.OK, CommunitySeed.Users(("7", "toxic_tony99")));

        var result = await SyncAsync();

        result.Added.ShouldBe(5);
        var members = await Members();
        members.Select(m => (m.TwitchLogin, m.DisplayRole)).ShouldBe([
            ("modmike", MemberRoles.Mod), ("nightowl", MemberRoles.Follower), ("pixelpanda_", MemberRoles.Sub), ("toxic_tony99", MemberRoles.Banned), ("vip_vicky", MemberRoles.Vip)]);
        members.Single(m => m.TwitchLogin == "pixelpanda_").FollowedAt.ShouldBe(new DateTimeOffset(2025, 3, 1, 10, 0, 0, TimeSpan.Zero));
        members.Single(m => m.TwitchLogin == "pixelpanda_").SubTier.ShouldBe("1000");
        // The channel itself is not a community member.
        members.ShouldNotContain(m => m.TwitchUserId == HubFactory.OwnerTwitchUserId);
    }

    [Fact]
    public async Task Sync_clears_roles_that_were_taken_away()
    {
        _factory.Twitch.On(CommunitySeed.Followers, HttpStatusCode.OK, CommunitySeed.Users(("1", "pixelpanda_")));
        _factory.Twitch.On(CommunitySeed.Subscriptions, HttpStatusCode.OK, CommunitySeed.Users(("1", "pixelpanda_")));
        _factory.Twitch.On(CommunitySeed.Vips, HttpStatusCode.OK, CommunitySeed.Users(("1", "pixelpanda_")));
        _factory.Twitch.On(CommunitySeed.Moderators, HttpStatusCode.OK, CommunitySeed.Users(("1", "pixelpanda_")));
        _factory.Twitch.On(CommunitySeed.Banned, HttpStatusCode.OK, CommunitySeed.Users(("1", "pixelpanda_")));
        await SyncAsync();
        _factory.Twitch.On(CommunitySeed.Followers, HttpStatusCode.OK, """{"data":[],"pagination":{}}""");
        CommunitySeed.EmptyLists(_factory, CommunitySeed.Followers);

        var result = await SyncAsync();

        result.Updated.ShouldBe(1);
        var m = (await Members()).Single();
        (m.IsSubscriber, m.IsVip, m.IsModerator, m.IsBanned, m.FollowedAt).ShouldBe((false, false, false, false, (DateTimeOffset?)null));
    }

    [Fact]
    public async Task A_renamed_follower_keeps_one_row()
    {
        CommunitySeed.EmptyLists(_factory, CommunitySeed.Followers);
        _factory.Twitch.On(CommunitySeed.Followers, HttpStatusCode.OK, CommunitySeed.Users(("1", "pixelpanda_")));
        await SyncAsync();
        _factory.Twitch.On(CommunitySeed.Followers, HttpStatusCode.OK, CommunitySeed.Users(("1", "pixel_panda_new")));

        await SyncAsync();

        var m = (await Members()).Single();
        m.TwitchLogin.ShouldBe("pixel_panda_new");
        m.TwitchUserId.ShouldBe("1");
    }

    [Fact]
    public async Task Discord_members_are_added_as_discord_only()
    {
        await DiscordSeed.ConnectAsync(_factory);
        CommunitySeed.EmptyLists(_factory);
        _factory.Twitch.On(CommunitySeed.DiscordMembers, HttpStatusCode.OK,
            """[{"user":{"id":"555","username":"nightowl","global_name":"Night Owl"},"joined_at":"2026-11-27T10:00:00+00:00"},{"user":{"id":"556","username":"tcbot","bot":true},"joined_at":"2026-11-27T10:00:00+00:00"}]""");

        await SyncAsync();
        await SyncAsync();

        var m = (await Members()).Single();
        m.DiscordUserId.ShouldBe("555");
        m.DiscordUsername.ShouldBe("nightowl");
        m.DisplayRole.ShouldBe(MemberRoles.Discord);
        m.JoinedDiscordAt.ShouldBe(new DateTimeOffset(2026, 11, 27, 10, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task Unsubscribing_clears_sub_months()
    {
        await Db(async c =>
        {
            var m = CommunityMember.FromTwitch("1", "pixelpanda_", "pixelpanda_", _factory.Clock.GetUtcNow());
            m.SetSubscription(true, "1000", 14);
            c.CommunityMembers.Add(m);
            return await c.SaveChangesAsync();
        });
        CommunitySeed.EmptyLists(_factory);

        await SyncAsync();

        var row = (await Members()).Single();
        (row.IsSubscriber, row.SubMonths).ShouldBe((false, 0));
    }

    [Fact]
    public async Task Discord_members_who_left_are_hidden()
    {
        await DiscordSeed.ConnectAsync(_factory);
        CommunitySeed.EmptyLists(_factory);
        _factory.Twitch.On(CommunitySeed.DiscordMembers, HttpStatusCode.OK,
            """[{"user":{"id":"555","username":"nightowl"},"joined_at":"2026-11-27T10:00:00+00:00"},{"user":{"id":"556","username":"leaver"},"joined_at":"2026-11-27T10:00:00+00:00"}]""");
        await SyncAsync();
        _factory.Twitch.On(CommunitySeed.DiscordMembers, HttpStatusCode.OK, """[{"user":{"id":"555","username":"nightowl"},"joined_at":"2026-11-27T10:00:00+00:00"}]""");

        await SyncAsync();

        (await Db(c => c.CommunityMembers.AsNoTracking().SingleAsync(m => m.DiscordUserId == "556"))).LeftDiscordAt.ShouldNotBeNull();
        using var client = await _factory.CreateSignedInClientAsync();
        var page = await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/members");
        page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("name").GetString()).ShouldBe(["nightowl"]);
        var pick = await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/members/discord");
        pick.EnumerateArray().Select(i => i.GetProperty("name").GetString()).ShouldBe(["nightowl"]);
    }
}
