using System.Threading.Channels;
using Identity.Application.Interfaces;
using Identity.Application.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Identity.Infrastructure.Security;

internal sealed class PasswordRecoveryWorker(IServiceScopeFactory scopes, ILogger<PasswordRecoveryWorker> logger)
    : BackgroundService, IPasswordRecoveryQueue
{
    private readonly Channel<string> requests = Channel.CreateBounded<string>(new BoundedChannelOptions(256)
    {
        SingleReader = true
    });

    public bool TryEnqueue(string email) => requests.Writer.TryWrite(email);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var email in requests.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var actions = scope.ServiceProvider.GetRequiredService<AccountActionService>();
                await actions.SendRecoveryAsync(email, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception)
            {
                logger.LogError("Password recovery request processing failed.");
            }
        }
    }
}
