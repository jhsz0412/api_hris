using Microsoft.EntityFrameworkCore;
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
        return services;
    }
}
