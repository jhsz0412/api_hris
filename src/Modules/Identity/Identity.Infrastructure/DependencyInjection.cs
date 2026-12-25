using Identity.Application.Interfaces;
using Identity.Application.Services;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Persistence.Repositories;
using Identity.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Identity.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddIdentityInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var connection = config.GetConnectionString("HrisSys")
            ?? throw new InvalidOperationException("Set ConnectionStrings:HrisSys.");
        services.AddDbContext<IdentityDbContext>(o => o.UseSqlServer(connection));
        services.AddScoped<IIdentityRepository, IdentityRepository>();
        services.AddSingleton<IPasswordService, PasswordService>();
        services.AddScoped<ITokenService, JwtTokenService>();
        services.AddScoped<AccountService>();
        services.AddScoped<AdministrationService>();
        services.AddScoped<AuditManagementService>();
        var settings = config.GetSection("Identity").Get<IdentitySettings>() ?? new();
        if (!settings.IsValid()) throw new InvalidOperationException("Invalid Identity settings.");
        services.AddSingleton(settings);
        services.AddScoped<CurrentAccess>();
        services.AddScoped<IAccessDirectory, IdentityAccessDirectory>();
        services.AddHostedService<ClientMetadataRetentionWorker>();
        services.AddHostedService<AuditRetentionWorker>();
        services.AddIdentityMfa().AddIdentityRecovery(config).AddIdentitySso(config).AddServiceAccounts();
        return services;
    }
}
