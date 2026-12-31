using Microsoft.EntityFrameworkCore;
using Approvals.Application;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Timekeeping.Application;
using Timekeeping.Infrastructure.Persistence;
using Timekeeping.Infrastructure.Repositories;

namespace Timekeeping.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddTimekeepingInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<TimekeepingDbContext>(options => options.UseSqlServer(config.GetConnectionString("HrisSys")));
        services.AddScoped<IRawAttendanceRepository, RawAttendanceRepository>();
        services.AddScoped<IRawAttendanceSource, LocalRawAttendanceSource>();
        services.AddScoped<RawAttendanceImportService>();
        services.AddScoped<SimulationAttendanceSeeder>();
        services.AddScoped<RawAttendanceService>();
        services.AddScoped<ExpectedWorkService>();
        services.AddScoped<AttendanceApplicationStore>();
        services.AddScoped<IAttendanceApplicationStore>(sp => sp.GetRequiredService<AttendanceApplicationStore>());
        services.AddScoped<IAttendanceAuthorizationReader>(sp => sp.GetRequiredService<AttendanceApplicationStore>());
        services.AddScoped<IAttendanceRawEvidence, RawAttendanceRepository>();
        services.AddScoped<AttendanceWorkContextService>();
        services.AddScoped<IAttendanceTypeRules, DtrApplicationRules>();
        services.AddScoped<IAttendanceTypeRules, ExcuseTardinessRules>();
        services.AddScoped<IAttendanceTypeRules, UndertimeApplicationRules>();
        services.AddScoped<IAttendanceTypeRules, OfficialBusinessRules>();
        services.AddScoped<IAttendanceTypeRules, RemoteWorkRules>();
        services.AddScoped<IAttendanceTypeRules, RestDayWorkRules>();
        return services;
    }

    public static IServiceCollection AddAttendanceApprovalIntegration<TCompany>(this IServiceCollection services)
        where TCompany : class, IAttendanceBackgroundCompany
    {
        services.AddScoped<IAttendanceBackgroundCompany, TCompany>();
        services.AddScoped<AttendanceApplicationService>();
        services.AddScoped<AttendanceApprovalAttempt>();
        services.AddScoped<AttendanceApprovalProcessor>();
        services.AddScoped<IApprovalSubmissionSource, AttendanceApproval>();
        services.AddScoped<IApprovalSubmissionSource>(sp => ActivatorUtilities.CreateInstance<AttendanceApproval>(sp, AttendanceApproval.OfficialBusinessCode));
        services.AddScoped<IApprovalOutcomeHandler, AttendanceApprovalOutcome>();
        services.AddScoped<IApprovalOutcomeHandler>(sp => ActivatorUtilities.CreateInstance<AttendanceApprovalOutcome>(sp, AttendanceApproval.OfficialBusinessCode));
        services.AddSingleton<IApprovalConsumerRegistration, AttendanceApprovalRegistration>();
        services.AddSingleton<IApprovalConsumerRegistration, OfficialBusinessApprovalRegistration>();
        services.AddHostedService<AttendanceApprovalRecovery>();
        return services;
    }
}
