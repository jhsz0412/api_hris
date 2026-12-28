using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PersonnelManagement.Application;
using PersonnelManagement.Infrastructure.Persistence;
using Approvals.Application;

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
        services.AddScoped<IEmployeeMovementRepository, EmployeeMovementRepository>();
        services.AddScoped<ContractTypeService>();
        services.AddScoped<EmployeeMovementTypeService>();
        services.AddScoped<EmploymentContractService>();
        services.AddScoped<EmployeeMovementService>();
        services.AddScoped<PersonnelOverviewService>();
        services.AddScoped<ContractApprovalAttempt>();
        services.AddScoped<ContractSubmissionProcessor>();
        services.AddScoped<IApprovalSubmissionSource, ContractApprovalSource>();
        services.AddScoped<IApprovalOutcomeHandler, ContractApprovalOutcomeHandler>();
        services.AddSingleton<IApprovalConsumerRegistration, ContractApprovalRegistration>();
        services.AddScoped<MovementApprovalAttempt>();
        services.AddScoped<MovementSubmissionProcessor>();
        services.AddScoped<IApprovalSubmissionSource, MovementApprovalSource>();
        services.AddScoped<IApprovalOutcomeHandler, MovementApprovalOutcomeHandler>();
        services.AddSingleton<IApprovalConsumerRegistration, MovementApprovalRegistration>();
        services.AddHostedService<ContractRecoveryWorker>();
        services.AddScoped<PersonnelReferenceSeeder>();
        return services;
    }
}
