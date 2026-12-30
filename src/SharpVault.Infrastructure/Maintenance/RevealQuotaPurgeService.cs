// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SharpVault.Application.Common.Diagnostics;
using SharpVault.Application.Common.Interfaces;

namespace SharpVault.Infrastructure.Maintenance;

public sealed partial class RevealQuotaPurgeService(
    IRevealQuotaStore quotaStore,
    IOptions<RecycleBinPurgeOptions> options,
    TimeProvider timeProvider,
    ILogger<RevealQuotaPurgeService> logger,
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
            await quotaStore.PurgeExpiredAsync(timeProvider.GetUtcNow(), cancellationToken);
            metrics.JobRunCompleted(BackgroundJobNames.RevealCounterPurge);
        }
        catch (Exception exception) when (!(exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            metrics.JobRunFailed(BackgroundJobNames.RevealCounterPurge);
            LogPurgeFailed(logger, exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Reveal counter purge failed ({ExceptionType})")]
    private static partial void LogPurgeFailed(ILogger logger, string exceptionType);
}
