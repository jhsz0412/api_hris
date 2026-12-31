using Approvals.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Scheduling.Application;

namespace Scheduling.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddSchedulingInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<SchedulingDbContext>(options => options.UseSqlServer(config.GetConnectionString("HrisSys")));
        services.AddScoped<ISchedulingStore, SchedulingStore>();
        services.AddScoped<IScheduleOvertimeCheck, NullScheduleOvertimeCheck>();
        services.AddScoped<ShiftService>();
        services.AddScoped<PatternService>();
        services.AddScoped<EmployeeScheduleService>();
        services.AddScoped<IEmployeeScheduleCalendar, EmployeeScheduleCalendar>();
        services.AddScoped<ICompanyCalendarConfiguration, CompanyCalendarService>();
        return services;
    }

    public static IServiceCollection AddScheduleChangeIntegration<TCompany>(this IServiceCollection services)
        where TCompany : class, IScheduleChangeBackgroundCompany
    {
        services.AddScoped<IScheduleChangeBackgroundCompany, TCompany>();
        services.AddScoped<ScheduleChangePlanner>();
        services.TryAddScoped<IScheduleChangeEvidence, EmptyScheduleChangeEvidence>();
        services.AddScoped<ScheduleChangeService>();
        services.AddScoped<ScheduleChangeProcessor>();
        services.AddScoped<ScheduleChangeAttempt>();
        services.AddScoped<IApprovalSubmissionSource, ScheduleChangeApproval>();
        services.AddScoped<IApprovalOutcomeHandler, ScheduleChangeOutcomeHandler>();
        services.AddSingleton<IApprovalConsumerRegistration, ScheduleChangeConsumerRegistration>();
        services.AddHostedService<ScheduleChangeRecovery>();
        return services;
    }
}
