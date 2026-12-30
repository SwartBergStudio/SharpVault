// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SharpVault.Application.Common.Diagnostics;
using SharpVault.Application.Features.KeyRotation;

namespace SharpVault.Infrastructure.Maintenance;

public sealed partial class KeyRewrapService(
    IDataKeyRewrapper rewrapper,
    IOptions<KeyRewrapOptions> options,
    TimeProvider timeProvider,
    ILogger<KeyRewrapService> logger,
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
            await rewrapper.RunOnceAsync(cancellationToken);
            metrics.JobRunCompleted(BackgroundJobNames.DataKeyRewrap);
        }
        catch (Exception exception) when (!(exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            metrics.JobRunFailed(BackgroundJobNames.DataKeyRewrap);
            LogRunFailed(logger, exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Data key rewrap run failed ({ExceptionType})")]
    private static partial void LogRunFailed(ILogger logger, string exceptionType);
}
