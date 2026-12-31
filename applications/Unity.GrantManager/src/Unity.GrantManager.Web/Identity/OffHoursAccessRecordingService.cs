using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Unity.GrantManager.AccessLogs;

namespace Unity.GrantManager.Web.Identity;

/// <summary>
/// Applies changed off-hours settings and saves collected activity once a minute, and once more on shutdown.
/// Runs on every web server because each one collects the activity of its own requests.
/// </summary>
internal sealed class OffHoursAccessRecordingService(
    IServiceScopeFactory scopeFactory,
    ILogger<OffHoursAccessRecordingService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The first settings read must not delay the host's startup path
        await Task.Yield();

        using var timer = new PeriodicTimer(Interval);
        try
        {
            do
            {
                await RunAsync(manager => manager.RefreshScheduleAsync(), "refresh the off-hours settings");
                await RunAsync(manager => manager.SaveCollectedAsync(stoppingToken), "save off-hours activity");
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await RunAsync(manager => manager.SaveCollectedAsync(cancellationToken), "save off-hours activity on shutdown");
    }

    private async Task RunAsync(Func<OffHoursAccessLogManager, Task> action, string description)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await action(scope.ServiceProvider.GetRequiredService<OffHoursAccessLogManager>());
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to {Description}; retrying within a minute.", description);
        }
    }
}
