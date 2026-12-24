using Identity.Application.Interfaces;
using Identity.Application.Services;
using Identity.Infrastructure.Persistence.Repositories;
using Identity.Infrastructure.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Identity.Infrastructure;

public static class MfaDependencyInjection
{
    public static IServiceCollection AddIdentityMfa(this IServiceCollection services)
    {
        services.AddDataProtection();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IMfaAuthenticator, MfaAuthenticator>();
        services.AddScoped<IMfaRepository, MfaRepository>();
        services.AddScoped<MfaService>();
        return services;
    }
}
