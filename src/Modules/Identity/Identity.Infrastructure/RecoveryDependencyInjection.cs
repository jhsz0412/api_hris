using Identity.Application.Interfaces;
using Identity.Application.Services;
using Identity.Infrastructure.Persistence.Repositories;
using Identity.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Identity.Infrastructure;

public static class RecoveryDependencyInjection
{
    public static IServiceCollection AddIdentityRecovery(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RecoveryOptions>()
            .Bind(configuration.GetSection("Identity:Recovery"))
            .Validate(o => o.IsValid(), "Configure a valid HTTPS frontend origin, SMTP settings and account link lifetimes.")
            .ValidateOnStart();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IAccountActionEmail, SmtpAccountActionEmail>();
        services.TryAddSingleton<ITransactionalEmail, SmtpTransactionalEmail>();
        services.AddScoped<IAccountActionStore, AccountActionStore>();
        services.AddScoped<AccountActionService>();
        services.AddSingleton<PasswordRecoveryWorker>();
        services.AddSingleton<IPasswordRecoveryQueue>(sp => sp.GetRequiredService<PasswordRecoveryWorker>());
        services.AddHostedService(sp => sp.GetRequiredService<PasswordRecoveryWorker>());
        return services;
    }
}
