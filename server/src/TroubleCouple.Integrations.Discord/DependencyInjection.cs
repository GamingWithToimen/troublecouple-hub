using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using TroubleCouple.Application.Abstractions;

namespace TroubleCouple.Integrations.Discord;

public static class DependencyInjection
{
    public const string BaseAddress = "https://discord.com/api/v10/";

    public static IServiceCollection AddDiscordIntegration(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<DiscordOptions>(configuration.GetSection(DiscordOptions.SectionName));

        // Reads are retried here; posts are retried by the outbox, so a slow Discord never posts an alert twice.
        services.AddHttpClient<IDiscordApi, DiscordApi>(c => c.BaseAddress = new Uri(BaseAddress))
            .AddStandardResilienceHandler(o =>
            {
                o.Retry.DisableForUnsafeHttpMethods();
                o.Retry.ShouldHandle = args => ValueTask.FromResult(args.Outcome.Result is { StatusCode: >= System.Net.HttpStatusCode.InternalServerError } || args.Outcome.Exception is HttpRequestException);
            });
        services.AddSingleton<IDiscordGateway, DiscordGateway>();
        return services;
    }
}
