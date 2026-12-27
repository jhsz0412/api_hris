using Approvals.Application;
using Approvals.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Approvals.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddApprovalsInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<ApprovalsDbContext>(options => options.UseSqlServer(config.GetConnectionString("HrisSys")));
        services.AddScoped<IApprovalWorkflowRepository, ApprovalWorkflowRepository>();
        services.AddScoped<ApprovalWorkflowService>();
        services.AddScoped<ApprovalWriteTransaction>();
        services.AddScoped<IApprovalExecutionRepository, ApprovalExecutionRepository>();
        services.AddScoped<ApprovalSubmissionService>();
        services.AddScoped<ApprovalSourceDirectory>();
        services.AddScoped<IApprovalConsumerService, ApprovalConsumerService>();
        services.AddScoped<ApprovalTaskService>();
        services.AddScoped<IApprovalInboxRepository, ApprovalInboxRepository>();
        services.AddScoped<ApprovalInboxService>();
        services.AddScoped<IApprovalOutcomeStore, ApprovalOutcomeStore>();
        services.AddScoped<ApprovalOutcomeDispatcher>();
        services.AddHostedService<ApprovalOutcomeWorker>();
        return services;
    }
}
