// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SharpVault.Application.Common.Diagnostics;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Infrastructure.Maintenance;

namespace SharpVault.Infrastructure.Users;

public sealed partial class SessionRevocationPurgeService(
    ISessionRevocationLedger ledger,
    IOptions<RecycleBinPurgeOptions> options,
    TimeProvider timeProvider,
    ILogger<SessionRevocationPurgeService> logger,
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
            await ledger.PurgeExpiredAsync(timeProvider.GetUtcNow(), cancellationToken);
            metrics.JobRunCompleted(BackgroundJobNames.SessionRevocationPurge);
        }
        catch (Exception exception) when (!(exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            metrics.JobRunFailed(BackgroundJobNames.SessionRevocationPurge);
            LogPurgeFailed(logger, exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Session revocation purge failed ({ExceptionType})")]
    private static partial void LogPurgeFailed(ILogger logger, string exceptionType);
}
