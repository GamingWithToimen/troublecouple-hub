using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;

namespace TroubleCouple.Api.IntegrationTests.Auth;

[Collection(DatabaseCollection.Name)]
public sealed class TwitchNotConfiguredTests(PostgresFixture db)
{
    /// <summary>A fresh checkout before the Twitch app exists: .env has no Twitch client id yet.</summary>
    private sealed class NoTwitchFactory(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Default", connectionString);
            builder.UseSetting("Database:MigrateOnStartup", "true");
            builder.UseSetting("DataProtection:KeyEncryptionKey", HubFactory.TestKeyEncryptionKey);
        }
    }

    [Fact]
    public async Task The_api_keeps_working_and_sign_in_explains_what_is_missing()
    {
        await using var factory = new NoTwitchFactory(db.ConnectionString);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        (await client.GetAsync(new Uri("/health/ready", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync(new Uri("/api/auth/session", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var login = await client.GetAsync(new Uri("/api/auth/login/twitch", UriKind.Relative));
        login.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await login.Content.ReadAsStringAsync()).ShouldContain("Twitch sign-in is not configured");
    }
}
