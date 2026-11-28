using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Infrastructure.Persistence;
using TroubleCouple.Infrastructure.Persistence.Interceptors;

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

        // Key ring in PostgreSQL. Encrypting the ring with DataProtection__KeyEncryptionKey is added
        // before the first token is stored (Phase 4, integrations.md §1.1).
        services.AddDataProtection()
            .SetApplicationName("TroubleCouple.Hub")
            .PersistKeysToDbContext<AppDbContext>();

        return services;
    }
}
