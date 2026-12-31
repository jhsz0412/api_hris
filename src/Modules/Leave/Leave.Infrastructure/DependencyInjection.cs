using Approvals.Application;
using Leave.Application;
using Leave.Infrastructure.Persistence;
using Scheduling.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Leave.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddLeaveInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<LeaveDbContext>(options => options.UseSqlServer(config.GetConnectionString("HrisSys")));
        services.AddScoped<LeaveWriteTransaction>();
        services.AddScoped<ILeavePolicyRepository, LeavePolicyRepository>();
        services.AddScoped<ILeaveBalanceRepository, LeaveBalanceRepository>();
        services.AddScoped<ILeaveApplicationRepository, LeaveApplicationRepository>();
        services.AddScoped<ILeaveCalendarProvider, LeaveCalendarProvider>();
        services.AddScoped<LeavePolicyService>();
        services.AddScoped<LeaveCalendarService>();
        services.AddScoped<IScheduleChangeLeaveCheck, ScheduleChangeLeaveCheck>();
        services.AddScoped<ILeaveWorkConflictReader, ScheduleChangeLeaveCheck>();
        services.AddScoped<IApprovedLeaveCoverageReader, ScheduleChangeLeaveCheck>();
        services.AddScoped<LeaveBalanceService>();
        services.AddScoped<LeaveCreditService>();
        services.AddScoped<ILeaveOvertimeCredits, LeaveOvertimeCreditService>();
        services.AddScoped<LeaveApplicationService>();
        services.AddHostedService<LeaveDraftAttachmentCleanup>();
        return services;
    }

    public static IServiceCollection AddLeaveApprovalIntegration<TRecoveryCompany>(this IServiceCollection services)
        where TRecoveryCompany : class, ILeaveRecoveryCompany
    {
        services.AddScoped<ILeaveRecoveryCompany, TRecoveryCompany>();
        services.AddScoped<ILeaveSubmissionStore, LeaveSubmissionStore>();
        services.AddScoped<LeaveApprovalAttempt>();
        services.AddScoped<LeaveSubmissionService>();
        services.AddScoped<LeaveAdministrationService>();
        services.AddScoped<LeaveSubmissionProcessor>();
        services.AddScoped<LeaveSubmissionSettlement>();
        services.AddScoped<IApprovalSubmissionSource, LeaveApprovalSource>();
        services.AddScoped<IApprovalOutcomeHandler, LeaveApprovalOutcomeHandler>();
        services.AddSingleton<IApprovalConsumerRegistration, LeaveApprovalRegistration>();
        services.AddHostedService<LeaveSubmissionRecovery>();
        return services;
    }
}
