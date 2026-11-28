using Microsoft.Extensions.DependencyInjection;
using TroubleCouple.Application.Auth;
using TroubleCouple.Application.Workspaces;

namespace TroubleCouple.Application;

public static class DependencyInjection
{
    /// <summary>Registers the application services (use cases). One extension per module as the hub grows.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<WorkspaceService>();
        services.AddScoped<TwitchSignInService>();
        services.AddScoped<SessionService>();
        return services;
    }
}
