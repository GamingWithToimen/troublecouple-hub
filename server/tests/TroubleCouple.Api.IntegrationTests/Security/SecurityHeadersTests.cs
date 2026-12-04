using Shouldly;

namespace TroubleCouple.Api.IntegrationTests.Security;

[Collection(DatabaseCollection.Name)]
public sealed class SecurityHeadersTests(PostgresFixture db)
{
    [Fact]
    public async Task Every_response_carries_the_security_headers()
    {
        await using var factory = new HubFactory(db.ConnectionString);
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative));

        string Header(string name) => string.Join(",", response.Headers.GetValues(name));
        Header("X-Content-Type-Options").ShouldBe("nosniff");
        Header("Referrer-Policy").ShouldBe("strict-origin-when-cross-origin");
        var permissions = Header("Permissions-Policy");
        permissions.ShouldContain("camera=()");
        permissions.ShouldContain("microphone=()");
        permissions.ShouldContain("geolocation=()");
        var csp = Header("Content-Security-Policy");
        csp.ShouldContain("default-src 'self'");
        csp.ShouldContain("frame-ancestors 'none'");
        csp.ShouldContain("img-src 'self' data: https://static-cdn.jtvnw.net https://clips-media-assets2.twitch.tv https://cdn.discordapp.com");
        csp.ShouldContain("connect-src 'self'");
    }

    [Fact]
    public async Task Errors_carry_the_headers_too()
    {
        await using var factory = new HubFactory(db.ConnectionString);
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/api/does-not-exist", UriKind.Relative));

        response.Headers.Contains("Content-Security-Policy").ShouldBeTrue();
    }

    [Fact]
    public async Task Outside_production_there_is_no_hsts()
    {
        await using var factory = new HubFactory(db.ConnectionString);
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative));

        response.Headers.Contains("Strict-Transport-Security").ShouldBeFalse();
    }
}
