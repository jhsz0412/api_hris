using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PersonnelManagement.Application;
using PersonnelManagement.Infrastructure.Persistence;

namespace PersonnelManagement.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddPersonnelManagementInfrastructure(this IServiceCollection services,
        IConfiguration config)
    {
        services.AddDbContext<PersonnelManagementDbContext>(options =>
            options.UseSqlServer(config.GetConnectionString("HrisSys")));
        services.AddScoped<PersonnelWriteTransaction>();
        services.AddScoped<IPersonnelReferenceRepository, PersonnelReferenceRepository>();
        services.AddScoped<IEmploymentContractRepository, EmploymentContractRepository>();
        services.AddScoped<ContractTypeService>();
        services.AddScoped<EmployeeMovementTypeService>();
        services.AddScoped<EmploymentContractService>();
        services.AddScoped<PersonnelReferenceSeeder>();
        return services;
    }
}
