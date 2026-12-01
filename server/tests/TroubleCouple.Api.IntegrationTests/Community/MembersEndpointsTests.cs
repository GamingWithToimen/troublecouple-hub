using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Application.Community;
using TroubleCouple.Domain.Clips;
using TroubleCouple.Domain.Community;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Community;

[Collection(DatabaseCollection.Name)]
public sealed class MembersEndpointsTests(PostgresFixture db) : IAsyncLifetime
{
    private HubFactory _factory = null!;
    private HttpClient _client = null!;

    private DateTimeOffset Now => _factory.Clock.GetUtcNow();

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        await CommunitySeed.ResetAsync(_factory);
        _client = await _factory.CreateSignedInClientAsync();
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

    private Task<CommunityMember> Add(string id, string login, Action<CommunityMember>? shape = null, int seenMinutesAgo = 60) => Db(async c =>
    {
        var m = CommunityMember.FromTwitch(id, login, login, Now.AddMinutes(-seenMinutesAgo));
        shape?.Invoke(m);
        c.CommunityMembers.Add(m);
        await c.SaveChangesAsync();
        return m;
    });

    private async Task<JsonElement> Get(string url)
    {
        using var response = await _client.GetAsync(url);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).Clone();
    }

    private static List<string> Names(JsonElement page) => [.. page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("name").GetString()!)];

    private async Task SeedRolesAsync()
    {
        await Add("1", "modmike", m => { m.SetModerator(true); m.SetFollowed(Now.AddYears(-1)); }, 5);
        await Add("2", "vip_vicky", m => m.SetVip(true), 30);
        await Add("3", "pixelpanda_", m => { m.SetSubscription(true, "1000", 14); m.SetFollowed(new DateTimeOffset(2025, 3, 1, 0, 0, 0, TimeSpan.Zero)); m.AddWatchMinutes(250); m.RecordChat(12, Now.AddMinutes(-10)); }, 10);
        await Add("4", "nightowl", m => m.SetFollowed(Now.AddDays(-3)), 120);
        await Add("5", "toxic_tony99", m => { m.SetModerator(true); m.SetBanned(true, Now.AddDays(-1)); }, 2000);
        await Db(async c =>
        {
            c.CommunityMembers.Add(CommunityMember.FromDiscord("555", "discord_dana", Now.AddDays(-2), Now));
            return await c.SaveChangesAsync();
        });
    }

    [Fact]
    public async Task Members_are_listed_by_last_seen_with_role_counts()
    {
        await SeedRolesAsync();

        var page = await Get("/api/members");

        Names(page).ShouldBe(["modmike", "pixelpanda_", "vip_vicky", "nightowl", "toxic_tony99", "discord_dana"]);
        var counts = page.GetProperty("counts");
        (counts.GetProperty("all").GetInt32(), counts.GetProperty("mod").GetInt32(), counts.GetProperty("vip").GetInt32(), counts.GetProperty("sub").GetInt32(),
            counts.GetProperty("follower").GetInt32(), counts.GetProperty("banned").GetInt32()).ShouldBe((6, 1, 1, 1, 1, 1));
        var panda = page.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("name").GetString() == "pixelpanda_");
        panda.GetProperty("role").GetString().ShouldBe("sub");
        panda.GetProperty("since").GetDateTimeOffset().ShouldBe(new DateTimeOffset(2025, 3, 1, 0, 0, 0, TimeSpan.Zero));
        panda.GetProperty("watchHours").GetInt32().ShouldBe(4);
        panda.GetProperty("chatMessages").GetInt32().ShouldBe(12);
        panda.GetProperty("online").GetBoolean().ShouldBeFalse(); // not live
        panda.GetProperty("discord").GetBoolean().ShouldBeFalse();
        page.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("name").GetString() == "discord_dana").GetProperty("role").GetString().ShouldBe("discord");
        (page.GetProperty("page").GetInt32(), page.GetProperty("totalPages").GetInt32(), page.GetProperty("total").GetInt32()).ShouldBe((1, 1, 6));
    }

    [Fact]
    public async Task A_lurker_from_the_chatter_list_is_a_viewer_and_not_counted_as_follower()
    {
        await SeedRolesAsync();
        await Add("7", "lurker_lou");

        var page = await Get("/api/members");
        page.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("name").GetString() == "lurker_lou").GetProperty("role").GetString().ShouldBe("viewer");
        page.GetProperty("counts").GetProperty("follower").GetInt32().ShouldBe(1);
        page.GetProperty("counts").GetProperty("all").GetInt32().ShouldBe(7);
        Names(await Get("/api/members?role=follower")).ShouldBe(["nightowl"]);
    }

    [Fact]
    public async Task Role_filter_and_search_combine()
    {
        await SeedRolesAsync();
        await Add("6", "panda_fan", m => m.SetFollowed(Now));

        Names(await Get("/api/members?role=follower")).ShouldBe(["panda_fan", "nightowl"]);
        Names(await Get("/api/members?q=PANDA")).ShouldBe(["pixelpanda_", "panda_fan"]);
        Names(await Get("/api/members?q=panda&role=sub")).ShouldBe(["pixelpanda_"]);
        Names(await Get("/api/members?q=dana")).ShouldBe(["discord_dana"]);
        Names(await Get("/api/members?q=%25")).ShouldBeEmpty(); // a literal %, not a wildcard
        (await Get("/api/members?q=panda")).GetProperty("counts").GetProperty("all").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Unknown_filters_fall_back_and_pages_are_clamped()
    {
        await Db(async c =>
        {
            for (var i = 0; i < 30; i++)
            {
                c.CommunityMembers.Add(CommunityMember.FromTwitch($"{100 + i}", $"viewer{i:00}", $"viewer{i:00}", Now.AddMinutes(-i)));
            }

            return await c.SaveChangesAsync();
        });

        var odd = await Get("/api/members?role=wizard&page=0");
        (odd.GetProperty("page").GetInt32(), odd.GetProperty("totalPages").GetInt32(), odd.GetProperty("total").GetInt32()).ShouldBe((1, 2, 30));
        Names(odd).Count.ShouldBe(25);
        var far = await Get("/api/members?page=999");
        far.GetProperty("page").GetInt32().ShouldBe(2);
        Names(far).ShouldBe(["viewer25", "viewer26", "viewer27", "viewer28", "viewer29"]);
        (await Get("/api/members?q=nobody&page=3")).GetProperty("page").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task The_drawer_shows_activity_clips_and_notes()
    {
        var panda = await Add("3", "pixelpanda_", m => { m.SetSubscription(true, "1000", 14); m.SetFollowed(new DateTimeOffset(2025, 3, 1, 0, 0, 0, TimeSpan.Zero)); });
        await Db(async c =>
        {
            c.ActivityEvents.Add(ActivityEvent.Create(ActivityTypes.Resubscribe, panda.Id, "pixelpanda_", """{"months":14,"tier":"1000"}""", Now.AddDays(-1), "a1"));
            c.ActivityEvents.Add(ActivityEvent.Create(ActivityTypes.Follow, panda.Id, "pixelpanda_", null, Now.AddDays(-300), "a2"));
            c.Clips.Add(Clip.FromTwitch(ClipKinds.Clip, "C1", "The scream that woke the neighbours", null, null, "pixelpanda_", Now.AddDays(-2), 30, 10, "", "", null, null, Now));
            var user = await c.Users.Select(u => u.Id).FirstAsync();
            c.MemberNotes.Add(MemberNote.Create(panda.Id, user, "Kind regular, ask about mod", Now.AddHours(-1)));
            return await c.SaveChangesAsync();
        });

        var drawer = await Get($"/api/members/{panda.Id}");

        drawer.GetProperty("name").GetString().ShouldBe("pixelpanda_");
        drawer.GetProperty("subMonths").GetInt32().ShouldBe(14);
        drawer.GetProperty("twitchLogin").GetString().ShouldBe("pixelpanda_");
        drawer.GetProperty("linked").GetBoolean().ShouldBeFalse();
        drawer.GetProperty("activity").EnumerateArray().Select(a => a.GetProperty("text").GetString()).ShouldBe([
            "Resubscribed for 14 months", "Created a clip: The scream that woke the neighbours", "Followed"]);
        var note = drawer.GetProperty("notes")[0];
        note.GetProperty("body").GetString().ShouldBe("Kind regular, ask about mod");
        note.GetProperty("author").GetString().ShouldNotBeNullOrEmpty();
        using var missing = await _client.GetAsync($"/api/members/{Guid.NewGuid()}");
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Notes_are_saved_with_their_author()
    {
        var panda = await Add("3", "pixelpanda_");

        using var created = await _client.PostAsJsonAsync($"/api/members/{panda.Id}/notes", new { body = "  Watch for spam  " });
        using var empty = await _client.PostAsJsonAsync($"/api/members/{panda.Id}/notes", new { body = " " });

        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var note = await created.Content.ReadFromJsonAsync<JsonElement>();
        note.GetProperty("body").GetString().ShouldBe("Watch for spam");
        note.GetProperty("author").GetString().ShouldNotBeNullOrEmpty();
        empty.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Db(c => c.MemberNotes.AsNoTracking().SingleAsync())).AuthorUserId.ShouldNotBeNull();
    }

    [Fact]
    public async Task Export_is_csv_with_quoting()
    {
        await Add("3", "pixelpanda_", m => { m.ApplyTwitch("pixelpanda_", "Panda, \"the\" Pixel"); m.SetFollowed(new DateTimeOffset(2025, 3, 1, 0, 0, 0, TimeSpan.Zero)); m.AddWatchMinutes(120); m.RecordChat(3, Now); });
        await Add("4", "nightowl", m => m.SetFollowed(Now));

        using var response = await _client.GetAsync("/api/members/export?q=panda");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("text/csv");
        response.Content.Headers.ContentDisposition!.FileName!.Trim('"').ShouldBe("members.csv");
        var lines = (await response.Content.ReadAsStringAsync()).TrimEnd().Split("\r\n");
        lines[0].ShouldBe("Name,Role,Since,Watch hours,Chat messages,Last seen,Twitch,Discord");
        lines.Length.ShouldBe(2);
        lines[1].ShouldBe("\"Panda, \"\"the\"\" Pixel\",Follower,2025-03-01,2,3,2026-11-28 14:50,pixelpanda_,");
    }

    [Fact]
    public async Task Export_neutralises_cells_a_spreadsheet_would_run_as_a_formula()
    {
        // A Discord nickname is free text; "=HYPERLINK(...)" must reach Excel as text, not as a live formula.
        await Db(async c =>
        {
            c.CommunityMembers.Add(CommunityMember.FromDiscord("901", "=HYPERLINK(\"http://x\",\"click\")", Now, Now));
            c.CommunityMembers.Add(CommunityMember.FromDiscord("902", "+cmd", Now, Now));
            c.CommunityMembers.Add(CommunityMember.FromDiscord("903", "@sum", Now, Now));
            c.CommunityMembers.Add(CommunityMember.FromDiscord("904", "-2+3", Now, Now));
            return await c.SaveChangesAsync();
        });

        using var response = await _client.GetAsync("/api/members/export");

        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain("\"'=HYPERLINK(\"\"http://x\"\",\"\"click\"\")\"");
        body.ShouldContain("'+cmd");
        body.ShouldContain("'@sum");
        body.ShouldContain("'-2+3");
        body.Split("\r\n").Skip(1).ShouldAllBe(line => line.Length == 0 || !"=+-@".Contains(line[0]));
    }

    [Fact]
    public async Task A_percent_sign_is_searched_literally()
    {
        await Add("1", "100%_real");
        await Add("2", "a_b");
        await Add("3", "axb");

        Names(await Get("/api/members?q=%25")).ShouldBe(["100%_real"]);
        Names(await Get("/api/members?q=a_b")).ShouldBe(["a_b"]);
        // The search is a LIKE on lower(...), which the trigram indexes on lower(...) serve.
        MemberService.Search(new[] { CommunityMember.FromTwitch("1", "x", "x", Now) }.AsQueryable(), "x").Expression.ToString().ShouldContain("Like");
    }
}
