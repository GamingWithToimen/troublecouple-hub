using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;

namespace TroubleCouple.Api.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public sealed class HealthTests(PostgresFixture db)
{
    [Fact]
    public async Task Live_endpoint_answers_without_authentication_and_reveals_no_details()
    {
        await using var factory = new HubFactory(db.ConnectionString);
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).ShouldBe("Healthy");
    }

    [Fact]
    public async Task Ready_endpoint_is_healthy_when_the_database_is_reachable_and_migrated()
    {
        await using var factory = new HubFactory(db.ConnectionString);
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Ready_endpoint_is_unhealthy_when_the_database_is_unreachable()
    {
        await using var factory = new UnreachableDatabaseFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }

    private sealed class UnreachableDatabaseFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Default", "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=2");
            builder.UseSetting("Database:MigrateOnStartup", "false");
            builder.UseSetting("DataProtection:KeyEncryptionKey", HubFactory.TestKeyEncryptionKey);
        }
    }
}
