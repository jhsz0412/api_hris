using Leave.Application;
using Leave.Infrastructure.Persistence;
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
        services.AddScoped<LeaveBalanceService>();
        services.AddScoped<LeaveApplicationService>();
        services.AddHostedService<LeaveDraftAttachmentCleanup>();
        return services;
    }
}
