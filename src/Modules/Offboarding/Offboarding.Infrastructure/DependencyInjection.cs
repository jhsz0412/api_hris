using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Offboarding.Application;
using Offboarding.Infrastructure.Persistence;

namespace Offboarding.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddOffboarding(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<OffboardingDbContext>(options => options.UseSqlServer(configuration.GetConnectionString("HrisSys"),
            sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "offboarding")));
        services.AddScoped<ITemplateRepository, TemplateRepository>();
        services.AddScoped<TemplateService>();
        return services;
    }
}
