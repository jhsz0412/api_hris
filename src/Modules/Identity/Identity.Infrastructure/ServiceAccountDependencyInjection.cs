using Identity.Application.Interfaces;
using Identity.Application.Services;
using Identity.Infrastructure.Persistence.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace Identity.Infrastructure;

public static class ServiceAccountDependencyInjection
{
    public static IServiceCollection AddServiceAccounts(this IServiceCollection services)
    {
        services.AddScoped<IServiceAccountRepository, ServiceAccountRepository>();
        services.AddScoped<ServiceAccountService>();
        return services;
    }
}
