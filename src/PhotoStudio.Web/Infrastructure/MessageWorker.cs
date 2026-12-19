using MediatR;
using PhotoStudio.Application.Features.Messaging;

namespace PhotoStudio.Web.Infrastructure;

/// <summary>Every 15 minutes: queues due WhatsApp reminders and sends them when the Cloud API is configured.</summary>
public class MessageWorker(IServiceScopeFactory scopes, ILogger<MessageWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<ISender>().Send(new ProcessMessagesCommand(), stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Processing WhatsApp reminders failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
