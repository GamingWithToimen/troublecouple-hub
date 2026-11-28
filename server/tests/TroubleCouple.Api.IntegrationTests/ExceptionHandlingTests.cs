using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace TroubleCouple.Api.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public sealed class ExceptionHandlingTests(PostgresFixture db)
{
    /// <summary>Adds a route that throws, so the global handler can be observed from the outside.</summary>
    private sealed class ThrowingFactory(string connectionString) : IDisposable, IAsyncDisposable
    {
        private readonly HubFactory _inner = new(connectionString);

        /// <summary>A signed-in client for the app with the throwing route (every /api route requires a session).</summary>
        public async Task<HttpClient> CreateClientAsync()
        {
            var client = _inner.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<IStartupFilter, ThrowFilter>()))
                .CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/complete");
            request.Headers.Add(Auth.FakeTwitchExternalHandler.TwitchIdHeader, HubFactory.OwnerTwitchUserId);
            using var _ = await client.SendAsync(request);
            return client;
        }

        public void Dispose() => _inner.Dispose();

        public ValueTask DisposeAsync() => _inner.DisposeAsync();
    }

    private sealed class ThrowFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.Map("/api/test/throw", a => a.Run(_ => throw new InvalidOperationException("secret internal detail")));
        };
    }

    [Fact]
    public async Task Unhandled_exceptions_become_a_500_problem_without_internal_details()
    {
        await using var factory = new ThrowingFactory(db.ConnectionString);
        using var client = await factory.CreateClientAsync();

        var response = await client.GetAsync(new Uri("/api/test/throw", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldNotContain("secret internal detail");
        body.ShouldNotContain("InvalidOperationException");
        using var json = JsonDocument.Parse(body);
        json.RootElement.GetProperty("status").GetInt32().ShouldBe(500);
        json.RootElement.GetProperty("title").GetString().ShouldBe("Something went wrong on our side");
        json.RootElement.GetProperty("traceId").GetString().ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Unknown_api_routes_return_a_404_problem()
    {
        await using var factory = new HubFactory(db.ConnectionString);
        using var client = await factory.CreateSignedInClientAsync();

        var response = await client.GetAsync(new Uri("/api/does-not-exist", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }
}
