using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Auth;
using TroubleCouple.Application.Clips;
using TroubleCouple.Infrastructure.Identity;
using TroubleCouple.Infrastructure.Jobs;
using TroubleCouple.Infrastructure.Media;
using TroubleCouple.Infrastructure.Outbox;
using TroubleCouple.Infrastructure.Persistence;
using TroubleCouple.Infrastructure.Persistence.Interceptors;
using TroubleCouple.Infrastructure.Security;
using TroubleCouple.Infrastructure.Twitch;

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
        services.AddSingleton<NotificationPushInterceptor>();
        services.AddDbContext<AppDbContext>((sp, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("ef_migrations_history"))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(sp.GetRequiredService<AuditableEntitiesInterceptor>(), sp.GetRequiredService<NotificationPushInterceptor>()));

        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        // Key ring in PostgreSQL, encrypted at rest with DataProtection__KeyEncryptionKey (D24). Fails fast without it.
        var keySection = configuration.GetSection(KeyEncryptionOptions.SectionName);
        var key = KeyEncryptionOptions.ParseKey(keySection[nameof(KeyEncryptionOptions.KeyEncryptionKey)]);
        services.Configure<KeyEncryptionOptions>(keySection);
        services.Configure<MediaOptions>(configuration.GetSection(MediaOptions.SectionName));
        services.AddSingleton<IMediaStore, FileMediaStore>();
        services.AddScoped<IWorkspaceWipe, WorkspaceWipe>();
        services.AddDataProtection()
            .SetApplicationName("TroubleCouple.Hub")
            .PersistKeysToDbContext<AppDbContext>()
            .AddKeyManagementOptions(o => o.XmlEncryptor = new AesGcmXmlEncryptor(key));
        services.AddSingleton<ITokenProtector, TokenProtector>();

        // Identity for users, roles and external logins only: no password sign-in is registered (ADR-004).
        services.AddIdentityCore<User>(o => o.User.RequireUniqueEmail = false)
            .AddRoles<Role>()
            .AddEntityFrameworkStores<AppDbContext>();
        services.AddScoped<IHubUsers, HubUsers>();
        services.Configure<BootstrapOptions>(configuration.GetSection(BootstrapOptions.SectionName));

        services.AddSingleton<OutboxProcessor>();
        services.AddHostedService<OutboxWorker>();
        services.AddHostedService<TwitchTokenValidationJob>();
        services.AddSingleton<TwitchEventSubService>();
        services.AddHostedService(sp => sp.GetRequiredService<TwitchEventSubService>());
        services.AddHostedService<LivePoller>();
        services.AddHostedService<DailySnapshotJob>();
        services.AddHostedService<ClipJobs>();
        services.AddHostedService<CommunityJobs>();
        services.AddHostedService<SessionJobs>();
        services.AddHostedService<NotificationJobs>();
        services.AddHostedService<RetentionJobs>();
        services.AddSingleton<DiscordJobs>();
        services.AddHostedService(sp => sp.GetRequiredService<DiscordJobs>());
        services.AddSingleton<IDiscordBotControl>(sp => sp.GetRequiredService<DiscordJobs>());
        return services;
    }
}
