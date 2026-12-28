using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Scheduling.Application;

namespace Scheduling.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddSchedulingInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<SchedulingDbContext>(options => options.UseSqlServer(config.GetConnectionString("HrisSys")));
        services.AddScoped<ISchedulingStore, SchedulingStore>();
        services.AddScoped<ShiftService>();
        services.AddScoped<PatternService>();
        services.AddScoped<EmployeeScheduleService>();
        services.AddScoped<IEmployeeScheduleCalendar, EmployeeScheduleCalendar>();
        services.AddScoped<ICompanyCalendarConfiguration, CompanyCalendarService>();
        return services;
    }
}
