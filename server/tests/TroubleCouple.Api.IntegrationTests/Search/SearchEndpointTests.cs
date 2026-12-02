using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Api.IntegrationTests.Community;
using TroubleCouple.Domain.Clips;
using TroubleCouple.Domain.Community;
using TroubleCouple.Domain.Sessions;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Search;

[Collection(DatabaseCollection.Name)]
public sealed class SearchEndpointTests(PostgresFixture db) : IAsyncLifetime
{
    private HubFactory _factory = null!;
    private HttpClient _client = null!;
    private Guid _category;
    private Guid _user;

    private DateTimeOffset Now => _factory.Clock.GetUtcNow();

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        await CommunitySeed.ResetAsync(_factory);
        _client = await _factory.CreateSignedInClientAsync();
        await Db(async c =>
        {
            var category = Category.Create("33", "Phasmophobia", "", Now);
            c.Categories.Add(category);
            _category = category.Id;
            _user = await c.Users.Select(u => u.Id).SingleAsync();
            return await c.SaveChangesAsync();
        });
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

    private async Task<T> Add<T>(T entity)
        where T : class =>
        await Db(async c =>
        {
            c.Add(entity);
            await c.SaveChangesAsync();
            return entity;
        });

    private Task<Broadcast> Stream(string title) =>
        Add(Broadcast.Create(new BroadcastDetails(title, _category, Now.AddDays(1), 120, null, [], false), BroadcastStatuses.Scheduled, _user, Now));

    private Task<Clip> Clip(string id, string title) =>
        Add(Domain.Clips.Clip.FromTwitch(ClipKinds.Clip, id, title, null, "Lethal Company", "pixelpanda_", Now, 20, 1, "", "https://clips.test/" + id, null, null, Now));

    private async Task<JsonElement[]> Search(string q, HttpClient? client = null) =>
        [.. (await (client ?? _client).GetFromJsonAsync<JsonElement>("/api/search?q=" + Uri.EscapeDataString(q))).EnumerateArray()];

    private async Task<string[]> Labels(string q) => [.. (await Search(q)).Select(r => r.GetProperty("kind").GetString() + ":" + r.GetProperty("label").GetString())];

    [Fact]
    public async Task Every_source_is_found_in_order_with_its_link()
    {
        var m = await Add(CommunityMember.FromTwitch("9", "ghostfan", "GhostFan", Now));
        var s = await Stream("Ghost night");
        var c = await Clip("A", "The ghost got us");
        var g = await Add(GamingSession.Create(_category, "Ghost hunting crew", Now.AddDays(2), "pc", 4, _user, null, "everyone", null, Now));

        var found = await Search("  GHOST ");

        found.Select(r => r.GetProperty("kind").GetString()).ShouldBe(["stream", "clip", "member", "session"]);
        found.Select(r => r.GetProperty("link").GetString()).ShouldBe([$"/streams?stream={s.Id}", $"/clips?clip={c.Id}", $"/community?member={m.Id}", $"/sessions?session={g.Id}"]);
        found.Select(r => r.GetProperty("icon").GetString()).ShouldBe(["radio", "film", "user", "pad"]);
    }

    [Fact]
    public async Task A_game_finds_its_streams_clips_and_sessions()
    {
        await Stream("Late one");
        await Clip("A", "Quota");
        (await Labels("phasmo")).ShouldBe(["stream:Late one"]);
        (await Labels("lethal")).ShouldBe(["clip:Quota"]);
    }

    [Fact]
    public async Task Streams_clips_and_sessions_show_their_date_in_workspace_time()
    {
        var s = await Stream("Dated stream");
        await Db(c => c.Database.ExecuteSqlInterpolatedAsync($"UPDATE streams SET starts_at = {new DateTimeOffset(2025, 12, 31, 23, 30, 0, TimeSpan.Zero)} WHERE id = {s.Id}"));
        await Clip("A", "Dated clip");
        await Add(CommunityMember.FromTwitch("9", "datedfan", "DatedFan", Now));
        await Add(GamingSession.Create(_category, "Dated crew", Now.AddDays(2), "pc", 4, _user, null, "everyone", null, Now));

        // 23:30 UTC on New Year's Eve is already 2026 in Amsterdam.
        (await Search("dated")).Select(r => r.GetProperty("sub").GetString()).ShouldBe(["Stream · 1 Jan 2026", "Clip · 28 Nov 2026", "Member", "Session · 30 Nov 2026"]);
    }

    [Fact]
    public async Task Percent_and_underscore_are_literal()
    {
        await Stream("Plain");
        await Stream("100% done");
        (await Labels("100%")).ShouldBe(["stream:100% done"]);
        (await Labels("_")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Archived_clips_and_deleted_streams_are_left_out()
    {
        var s = await Stream("Gone");
        var c = await Clip("A", "Gone too");
        await Db(x => x.Database.ExecuteSqlInterpolatedAsync($"UPDATE streams SET deleted_at = now() WHERE id = {s.Id}"));
        await Db(x => x.Database.ExecuteSqlInterpolatedAsync($"UPDATE clips SET hub_status = 'archived' WHERE id = {c.Id}"));
        (await Labels("gone")).ShouldBeEmpty();
    }

    [Fact]
    public async Task At_most_eight()
    {
        for (var i = 0; i < 10; i++)
        {
            await Stream($"Run {i}");
        }

        (await Search("run")).Length.ShouldBe(8);
    }

    [Fact]
    public async Task Blank_is_empty()
    {
        await Stream("Run");
        (await Search("   ")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Over_100_characters_is_400() =>
        (await _client.GetAsync(new Uri("/api/search?q=" + new string('a', 101), UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

    [Fact]
    public async Task Anonymous_gets_401()
    {
        using var anonymous = _factory.CreateClient();
        (await anonymous.GetAsync(new Uri("/api/search?q=a", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_moderator_without_areas_finds_no_streams_clips_or_members()
    {
        await Stream("Ghost");
        await Clip("A", "Ghost");
        await Add(CommunityMember.FromTwitch("9", "ghost", "Ghost", Now));
        var (client, restore) = await _factory.CreateModeratorClientAsync();
        await using (restore)
        using (client)
        {
            (await Search("ghost", client)).ShouldBeEmpty();
        }
    }
}
