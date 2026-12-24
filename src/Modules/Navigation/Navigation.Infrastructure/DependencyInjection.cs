using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Navigation.Application.Interfaces;
using Navigation.Application.Services;
using Navigation.Infrastructure.Persistence;
using Navigation.Infrastructure.Persistence.Repositories;

namespace Navigation.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddNavigationInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var connection = config.GetConnectionString("HrisSys")
            ?? throw new InvalidOperationException("Set ConnectionStrings:HrisSys.");
        services.AddDbContext<NavigationDbContext>(o => o.UseSqlServer(connection));
        services.AddScoped<INavigationRepository, NavigationRepository>();
        services.AddScoped<NavigationService>();
        services.AddScoped<NavigationSeeder>();
        return services;
    }
}
