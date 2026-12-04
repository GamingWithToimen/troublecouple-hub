using System.Net;
using Shouldly;

namespace TroubleCouple.Api.IntegrationTests;

/// <summary>Production (Phase 11): the API serves the built SPA from Spa:Root, with deep links falling back to index.html.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class SpaHostingTests(PostgresFixture db) : IAsyncLifetime
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"tc-spa-{Guid.NewGuid():N}");
    private HubFactory _factory = null!;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(Path.Combine(_root, "assets"));
        await File.WriteAllTextAsync(Path.Combine(_root, "index.html"), "<!doctype html><title>TroubleCouple Hub</title>");
        await File.WriteAllTextAsync(Path.Combine(_root, "assets", "app.js"), "console.log('hub')");
        _factory = new HubFactory(db.ConnectionString, new Dictionary<string, string> { ["Spa:Root"] = _root });
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        Directory.Delete(_root, recursive: true);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/settings/integrations")]
    [InlineData("/streams")]
    public async Task Pages_and_deep_links_get_the_app(string path)
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync(new Uri(path, UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("text/html");
        (await response.Content.ReadAsStringAsync()).ShouldContain("TroubleCouple Hub");
    }

    [Fact]
    public async Task Built_files_are_served_as_they_are()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync(new Uri("/assets/app.js", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).ShouldContain("hub");
    }

    [Theory]
    [InlineData("/api/does-not-exist")]
    [InlineData("/hubs/nothing")]
    [InlineData("/health/nothing")]
    [InlineData("/assets/missing.js")]
    public async Task Unknown_api_and_missing_files_stay_404(string path)
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync(new Uri(path, UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType?.MediaType.ShouldNotBe("text/html");
    }

    [Fact]
    public async Task The_api_keeps_working()
    {
        using var client = _factory.CreateClient();

        (await client.GetAsync(new Uri("/health/live", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync(new Uri("/api/workspace", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
