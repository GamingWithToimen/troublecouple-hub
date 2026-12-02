using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Api.IntegrationTests.Community;
using TroubleCouple.Application.Notifications;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Notifications;

[Collection(DatabaseCollection.Name)]
public sealed class NotificationsEndpointsTests(PostgresFixture db) : IAsyncLifetime
{
    private HubFactory _factory = null!;
    private HttpClient _client = null!;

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

    private async Task Raise(string text, string? key = null, string type = "new_follower")
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var ctx = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await NotificationService.RaiseAsync(
            ctx, _factory.Clock.GetUtcNow(), new NotificationDraft(type, "heart", [new(text, true), new(" followed", false)], "/community", key), CancellationToken.None);
        await ctx.SaveChangesAsync();
    }

    private Task<JsonElement> List(int page = 1) => _client.GetFromJsonAsync<JsonElement>($"/api/notifications?page={page}");

    private async Task Sql(FormattableString sql)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.ExecuteSqlInterpolatedAsync(sql);
    }

    [Fact]
    public async Task Raise_respects_the_in_app_cell()
    {
        await Sql($"UPDATE notification_preferences SET enabled = false WHERE event_type = 'new_follower' AND channel = 'in_app'");

        await Raise("Viewer9");

        var list = await List();
        list.GetProperty("items").GetArrayLength().ShouldBe(0);
        list.GetProperty("unread").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Raise_twice_with_the_same_dedupe_key_keeps_one_row()
    {
        await Raise("Viewer9", "follow:m1");
        await Raise("Viewer9", "follow:m1");

        (await List()).GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task List_is_newest_first_twenty_per_page_and_only_mine()
    {
        for (var i = 1; i <= 21; i++)
        {
            await Raise($"v{i}");
            _factory.Clock.Advance(TimeSpan.FromSeconds(1));
        }

        await Sql($"INSERT INTO users (id, display_name, team_role, email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count, bio, language, time_zone, created_at, updated_at) SELECT '00000000-0000-0000-0000-000000000009', 'Other', team_role, false, false, false, false, 0, bio, language, time_zone, created_at, updated_at FROM users LIMIT 1");
        await Sql($"UPDATE notifications SET user_id = '00000000-0000-0000-0000-000000000009' WHERE title::text LIKE '%\"v21\"%'");

        var list = await List();

        list.GetProperty("totalPages").GetInt32().ShouldBe(1);
        list.GetProperty("unread").GetInt32().ShouldBe(20);
        var items = list.GetProperty("items");
        items.GetArrayLength().ShouldBe(20);
        var first = items[0];
        first.GetProperty("title")[0].GetProperty("text").GetString().ShouldBe("v20");
        first.GetProperty("title")[0].GetProperty("bold").GetBoolean().ShouldBeTrue();
        first.GetProperty("icon").GetString().ShouldBe("heart");
        first.GetProperty("link").GetString().ShouldBe("/community");
        first.GetProperty("unread").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Read_all_sets_read_at_once()
    {
        await Raise("a");
        (await _client.PostAsync(new Uri("/api/notifications/read-all", UriKind.Relative), null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        _factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await _client.PostAsync(new Uri("/api/notifications/read-all", UriKind.Relative), null);

        var list = await List();
        list.GetProperty("unread").GetInt32().ShouldBe(0);
        list.GetProperty("items")[0].GetProperty("unread").GetBoolean().ShouldBeFalse();
        await using var scope = _factory.Services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Notifications.SingleAsync()).ReadAt.ShouldBe(_factory.Clock.GetUtcNow().AddMinutes(-1));
    }

    [Fact]
    public async Task Anonymous_gets_401()
    {
        using var anonymous = _factory.CreateClient();
        (await anonymous.GetAsync(new Uri("/api/notifications", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
