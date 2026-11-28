using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public sealed class CategoriesEndpointTests(PostgresFixture db) : IAsyncLifetime
{
    private HubFactory _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.ExecuteSqlRawAsync(
                "TRUNCATE outbox_messages, streams, categories, audit_log, integrations, notification_preferences, user_preferences, user_roles, user_logins, users CASCADE");
        }

        _client = await _factory.CreateSignedInClientAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<JsonElement> Search(string q) =>
        (await _client.GetFromJsonAsync<JsonElement>(new Uri($"/api/categories?q={Uri.EscapeDataString(q)}", UriKind.Relative)))!;

    private const string LethalJson = """{"data":[{"id":"1234","name":"Lethal Company","box_art_url":"https://static-cdn.jtvnw.net/ttv-boxart/1234-{width}x{height}.jpg"}]}""";

    [Fact]
    public async Task Search_asks_twitch_and_remembers_the_categories()
    {
        _factory.Twitch.On("GET api.twitch.tv/helix/search/categories", HttpStatusCode.OK, LethalJson);

        var result = await Search("lethal");

        result.GetArrayLength().ShouldBe(1);
        result[0].GetProperty("name").GetString().ShouldBe("Lethal Company");
        result[0].GetProperty("twitchId").GetString().ShouldBe("1234");
        result[0].GetProperty("boxArtUrl").GetString().ShouldBe("https://static-cdn.jtvnw.net/ttv-boxart/1234-285x380.jpg");
        result[0].GetProperty("id").GetGuid().ShouldNotBe(Guid.Empty);

        // The same query within 10 minutes comes from the cache, and the id stays the same.
        (await Search("Lethal"))[0].GetProperty("id").GetGuid().ShouldBe(result[0].GetProperty("id").GetGuid());
        _factory.Twitch.Calls.Count(c => c.Route.EndsWith("/search/categories", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Fact]
    public async Task An_empty_query_lists_recently_used_categories_first()
    {
        _factory.Twitch.On("GET api.twitch.tv/helix/search/categories", HttpStatusCode.OK, LethalJson);
        await Search("lethal");
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await context.Categories.SingleAsync()).MarkUsed(_factory.Clock.GetUtcNow());
            await context.SaveChangesAsync();
        }

        var recent = await Search("");

        recent.GetArrayLength().ShouldBe(1);
        recent[0].GetProperty("name").GetString().ShouldBe("Lethal Company");
    }

    [Fact]
    public async Task Without_twitch_the_search_falls_back_to_known_categories()
    {
        _factory.Twitch.On("GET api.twitch.tv/helix/search/categories", HttpStatusCode.OK, LethalJson);
        await Search("lethal");
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.ExecuteSqlRawAsync("UPDATE integrations SET state = 'disconnected'");
        }

        var result = await Search("compa");

        result.GetArrayLength().ShouldBe(1);
        result[0].GetProperty("name").GetString().ShouldBe("Lethal Company");
    }

    [Fact]
    public async Task Categories_need_a_session()
    {
        using var anonymous = _factory.CreateClient();
        (await anonymous.GetAsync(new Uri("/api/categories?q=x", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
