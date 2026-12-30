// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SharpVault.Application.Common.Diagnostics;
using SharpVault.Application.Features.Users.Scheduling;

namespace SharpVault.Infrastructure.Maintenance;

public sealed partial class ScheduledLockService(
    IScheduledLockRunner runner,
    IOptions<ScheduledLockOptions> options,
    TimeProvider timeProvider,
    ILogger<ScheduledLockService> logger,
    SharpVaultMetrics metrics) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            return;
        }

        try
        {
            await Task.Delay(settings.InitialDelay, timeProvider, stoppingToken);
            await RunOnceAsync(stoppingToken);

            using var timer = new PeriodicTimer(settings.Interval, timeProvider);
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await RunOnceAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await runner.RunOnceAsync(cancellationToken);
            metrics.JobRunCompleted(BackgroundJobNames.ScheduledLocks);
        }
        catch (Exception exception) when (!(exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            metrics.JobRunFailed(BackgroundJobNames.ScheduledLocks);
            LogRunFailed(logger, exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Scheduled lock run failed ({ExceptionType})")]
    private static partial void LogRunFailed(ILogger logger, string exceptionType);
}
