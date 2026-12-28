using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Organization.Application.Interfaces;
using Organization.Application.Services;
using Organization.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence.Repositories;
using Organization.Infrastructure.Storage;

namespace Organization.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddCareersOrganizationDirectory(this IServiceCollection services) =>
        services.AddScoped<ICareersOrganizationDirectory, CareersOrganizationDirectory>();

    public static IServiceCollection AddOrganizationInfrastructure(this IServiceCollection services, IConfiguration config,
        IHostEnvironment? environment = null)
    {
        services.AddDbContext<OrganizationDbContext>(o => o.UseSqlServer(config.GetConnectionString("HrisSys")));
        services.AddScoped<ICompanyRepository, CompanyRepository>();
        services.AddScoped<CompanyService>();
        services.AddScoped<ICompanyEmploymentService, CompanyEmploymentService>();
        services.AddScoped<IOrganizationRepository, OrganizationRepository>();
        services.AddScoped<IApprovalOrganizationDirectory, ApprovalOrganizationDirectory>();
        services.AddScoped<ILeaveOrganizationDirectory, LeaveOrganizationDirectory>();
        services.AddScoped<ITimekeepingOrganizationDirectory, TimekeepingOrganizationDirectory>();
        services.AddScoped<IEmployeeDocumentRepository, EmployeeDocumentRepository>();
        services.AddScoped<EmployeeService>();
        services.AddScoped<EmployeeProfileService>();
        services.AddScoped<EmployeeDocumentTypeService>();
        services.AddScoped<EmployeeDocumentService>();
        services.AddScoped<DepartmentService>();
        services.AddScoped<PositionService>();
        services.AddScoped<DepartmentPositionService>();
        services.AddScoped<EmploymentTypeService>();
        services.AddScoped<EmploymentStatusService>();
        var documentSettings = new DocumentStorageSettings();
        config.GetSection("Documents").Bind(documentSettings);
        documentSettings.Validate();
        services.AddSingleton(documentSettings);
        services.AddSingleton<IFileStorage>(sp => new LocalFileStorage(documentSettings,
            environment?.ContentRootPath ?? sp.GetRequiredService<IHostEnvironment>().ContentRootPath));
        services.AddSingleton<IFileMalwareScanner, SignatureMalwareScanner>();
        return services;
    }
}
