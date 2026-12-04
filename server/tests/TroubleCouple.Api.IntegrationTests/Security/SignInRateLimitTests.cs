using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace TroubleCouple.Api.IntegrationTests.Security;

[Collection(DatabaseCollection.Name)]
public sealed class SignInRateLimitTests(PostgresFixture db)
{
    private static readonly Uri Login = new("/api/auth/login/twitch", UriKind.Relative);

    /// <summary>Like a request arriving from Caddy on the compose network.</summary>
    private HubFactory BehindProxy(bool trusted) => new(
        db.ConnectionString,
        trusted ? new Dictionary<string, string> { ["Proxy:KnownNetwork"] = "10.0.0.0/8" } : null)
    {
        ExtraServices = s => s.AddSingleton<IStartupFilter>(new FromAddress(IPAddress.Parse("10.0.0.5"))),
    };

    [Fact]
    public async Task Sign_in_is_limited_per_client()
    {
        await using var factory = BehindProxy(trusted: false);
        using var client = factory.CreateClient(new() { AllowAutoRedirect = false });

        for (var i = 0; i < 20; i++)
        {
            (await client.GetAsync(Login)).StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests);
        }

        var limited = await client.GetAsync(Login);
        limited.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        limited.Headers.RetryAfter.ShouldNotBeNull();
        (await limited.Content.ReadAsStringAsync()).ShouldContain("Too many sign-in attempts");
    }

    [Fact]
    public async Task The_session_check_is_not_limited()
    {
        await using var factory = BehindProxy(trusted: false);
        using var client = factory.CreateClient();

        for (var i = 0; i < 25; i++)
        {
            (await client.GetAsync(new Uri("/api/auth/session", UriKind.Relative))).StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests);
        }
    }

    [Fact]
    public async Task Behind_a_trusted_proxy_each_visitor_has_their_own_limit()
    {
        await using var factory = BehindProxy(trusted: true);
        using var client = factory.CreateClient(new() { AllowAutoRedirect = false });

        for (var i = 0; i < 20; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Login);
            request.Headers.Add("X-Forwarded-For", "203.0.113.1");
            await client.SendAsync(request);
        }

        using var other = new HttpRequestMessage(HttpMethod.Get, Login);
        other.Headers.Add("X-Forwarded-For", "203.0.113.2");
        (await client.SendAsync(other)).StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task An_untrusted_proxy_cannot_spoof_the_visitor()
    {
        await using var factory = BehindProxy(trusted: false);
        using var client = factory.CreateClient(new() { AllowAutoRedirect = false });

        for (var i = 0; i < 20; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Login);
            request.Headers.Add("X-Forwarded-For", $"203.0.113.{i + 1}");
            await client.SendAsync(request);
        }

        (await client.GetAsync(Login)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    private sealed class FromAddress(IPAddress address) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = address;
                return nextMiddleware(context);
            });
            next(app);
        };
    }
}
