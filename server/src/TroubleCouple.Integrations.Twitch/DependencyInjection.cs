using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using TroubleCouple.Application.Abstractions;

namespace TroubleCouple.Integrations.Twitch;

public static class DependencyInjection
{
    public static IServiceCollection AddTwitchIntegration(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<TwitchOptions>(configuration.GetSection(TwitchOptions.SectionName));
        services.AddScoped<ITwitchTokens, TwitchTokenStore>();

        // Reads are retried here (jitter, circuit breaker, timeouts); writes are retried by the outbox instead,
        // so a slow Twitch never creates a schedule segment twice.
        services.AddHttpClient<ITwitchApi, TwitchApi>(c => c.BaseAddress = new Uri("https://api.twitch.tv/helix/"))
            .AddStandardResilienceHandler(o => o.Retry.DisableForUnsafeHttpMethods());
        services.AddHttpClient(TwitchTokenStore.IdentityClient)
            .AddStandardResilienceHandler(o => o.Retry.DisableForUnsafeHttpMethods());
        return services;
    }
}
