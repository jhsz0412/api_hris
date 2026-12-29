using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Onboarding.Application;
using Onboarding.Infrastructure.Persistence;

namespace Onboarding.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddOnboarding(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<OnboardingDbContext>(options => options.UseSqlServer(configuration.GetConnectionString("HrisSys"),
            sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "onboarding")));
        services.AddScoped<ITemplateRepository, TemplateRepository>();
        services.AddScoped<TemplateService>();
        services.AddScoped<IOnboardingRepository, OnboardingRepository>();
        services.AddScoped<EmployeeOnboardingService>();
        return services;
    }
}
