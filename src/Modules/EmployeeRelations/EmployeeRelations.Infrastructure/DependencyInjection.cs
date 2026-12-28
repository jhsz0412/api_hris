using EmployeeRelations.Application;
using EmployeeRelations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Approvals.Application;

namespace EmployeeRelations.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddEmployeeRelationsInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<EmployeeRelationsDbContext>(options =>
            options.UseSqlServer(config.GetConnectionString("HrisSys")));
        services.AddScoped<EmployeeRelationsWriteTransaction>();
        services.AddScoped<IEmployeeRelationsReferenceRepository, EmployeeRelationsReferenceRepository>();
        services.AddScoped<EmployeeRelationsReferenceService>();
        services.AddScoped<EmployeeRelationsReferenceSeeder>();
        services.AddScoped<ICodeOfConductRepository, CodeOfConductRepository>();
        services.AddScoped<CodeOfConductService>();
        services.AddScoped<IIncidentReportRepository, IncidentReportRepository>();
        services.AddScoped<IIncidentAttachmentStorage, IncidentAttachmentStorage>();
        services.AddScoped<IncidentReportService>();
        services.AddScoped<IDisciplinaryCaseRepository, DisciplinaryCaseRepository>();
        services.AddScoped<DisciplinaryCaseService>();
        services.AddScoped<INoticeToExplainRepository, NoticeToExplainRepository>();
        services.AddScoped<NoticeToExplainService>();
        services.AddScoped<IInvestigationRepository, InvestigationRepository>();
        services.AddScoped<InvestigationService>();
        services.AddScoped<IDisciplinaryActionRepository, DisciplinaryActionRepository>();
        services.AddScoped<DisciplinaryActionService>();
        services.AddScoped<EmployeeRelationsApprovalAttempt>();
        services.AddScoped<IApprovalSubmissionSource, NoticeToExplainApprovalSource>();
        services.AddScoped<IApprovalSubmissionSource, NoticeOfDecisionApprovalSource>();
        services.AddScoped<IApprovalOutcomeHandler, NoticeToExplainApprovalOutcomeHandler>();
        services.AddScoped<IApprovalOutcomeHandler, NoticeOfDecisionApprovalOutcomeHandler>();
        services.AddSingleton<IApprovalConsumerRegistration, NoticeToExplainApprovalRegistration>();
        services.AddSingleton<IApprovalConsumerRegistration, NoticeOfDecisionApprovalRegistration>();
        services.AddScoped<NoticeToExplainSubmissionProcessor>();
        services.AddScoped<NoticeOfDecisionSubmissionProcessor>();
        services.AddHostedService<EmployeeRelationsApprovalRecoveryWorker>();
        services.AddScoped<EmployeeRelationsOverviewService>();
        return services;
    }
}
