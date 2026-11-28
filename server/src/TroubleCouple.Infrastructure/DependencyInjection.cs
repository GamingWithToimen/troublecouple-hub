using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Infrastructure.Persistence;
using TroubleCouple.Infrastructure.Persistence.Interceptors;
using TroubleCouple.Infrastructure.Security;

namespace TroubleCouple.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("ConnectionStrings:Default is not configured. Copy .env.example to .env and fill it in.");
        }

        services.AddSingleton<AuditableEntitiesInterceptor>();
        services.AddDbContext<AppDbContext>((sp, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("ef_migrations_history"))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(sp.GetRequiredService<AuditableEntitiesInterceptor>()));

        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        // Key ring in PostgreSQL, encrypted at rest with DataProtection__KeyEncryptionKey (D24). Fails fast without it.
        var keySection = configuration.GetSection(KeyEncryptionOptions.SectionName);
        var key = KeyEncryptionOptions.ParseKey(keySection[nameof(KeyEncryptionOptions.KeyEncryptionKey)]);
        services.Configure<KeyEncryptionOptions>(keySection);
        services.AddDataProtection()
            .SetApplicationName("TroubleCouple.Hub")
            .PersistKeysToDbContext<AppDbContext>()
            .AddKeyManagementOptions(o => o.XmlEncryptor = new AesGcmXmlEncryptor(key));
        services.AddSingleton<ITokenProtector, TokenProtector>();

        return services;
    }
}
