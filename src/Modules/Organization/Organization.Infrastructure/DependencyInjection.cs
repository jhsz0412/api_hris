using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Organization.Application.Interfaces;
using Organization.Application.Services;
using Organization.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence.Repositories;

namespace Organization.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddOrganizationInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<OrganizationDbContext>(o => o.UseSqlServer(config.GetConnectionString("HrisSys")));
        services.AddScoped<IOrganizationRepository, OrganizationRepository>();
        services.AddScoped<EmployeeService>();
        services.AddScoped<EmployeeProfileService>();
        services.AddScoped<DepartmentService>();
        services.AddScoped<PositionService>();
        services.AddScoped<DepartmentPositionService>();
        services.AddScoped<EmploymentTypeService>();
        services.AddScoped<EmploymentStatusService>();
        return services;
    }
}
