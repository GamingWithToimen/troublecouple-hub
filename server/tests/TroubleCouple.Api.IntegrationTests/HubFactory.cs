using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace TroubleCouple.Api.IntegrationTests;

/// <summary>The API wired to a real database, with a controllable clock.</summary>
public sealed class HubFactory(string connectionString) : WebApplicationFactory<Program>
{
    /// <summary>A fixed test key for the Data Protection key ring (never used outside tests).</summary>
    public const string TestKeyEncryptionKey = "dGVzdC1rZXktZm9yLWludGVncmF0aW9uLXRlc3RzISE=";

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 11, 28, 13, 50, 0, TimeSpan.Zero));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", connectionString);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("DataProtection:KeyEncryptionKey", TestKeyEncryptionKey);
        builder.ConfigureServices(services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(Clock)));
    }
}
