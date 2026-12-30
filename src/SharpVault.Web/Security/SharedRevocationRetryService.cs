// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Claims;

namespace SharpVault.Web.Security;

public sealed partial class SharedRevocationRetryService(
    PendingSharedRevocations pending,
    IServiceScopeFactory scopes,
    TimeProvider timeProvider,
    ILogger<SharedRevocationRetryService> logger) : BackgroundService
{
    private const int MaxParallelRetries = 16;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PendingSharedRevocations.RetryPeriod, timeProvider);
        while (!stoppingToken.IsCancellationRequested && await WaitForTickAsync(timer, stoppingToken))
        {
            await RetryDueSafelyAsync(stoppingToken);
        }
    }

    private static async Task<bool> WaitForTickAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private async Task RetryDueSafelyAsync(CancellationToken stoppingToken)
    {
        try
        {
            await RetryDueAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            LogPassFailed(logger, exception.GetType().Name);
        }
    }

    private Task RetryDueAsync(CancellationToken stoppingToken)
    {
        var options = new ParallelOptions { MaxDegreeOfParallelism = MaxParallelRetries, CancellationToken = stoppingToken };
        return Parallel.ForEachAsync(
            pending.TakeDue(timeProvider.GetUtcNow()),
            options,
            async (due, cancellationToken) => await RetryAsync(due.SessionId, due.Principal, due.Held, due.ExpiresAt, cancellationToken));
    }

    private async Task RetryAsync(string sessionId, ClaimsPrincipal principal, HeldAccessToken held, DateTimeOffset expiresAt, CancellationToken stoppingToken)
    {
        if (expiresAt <= timeProvider.GetUtcNow())
        {
            pending.Remove(sessionId);
            return;
        }

        var outcome = await RetryOneAsync(principal, held, stoppingToken);
        if (pending.Complete(sessionId, outcome) && outcome == SharedRevokeOutcome.Failed)
        {
            LogGaveUp(logger, PendingSharedRevocations.MaxAttempts);
        }
    }

    private async Task<SharedRevokeOutcome> RetryOneAsync(ClaimsPrincipal principal, HeldAccessToken held, CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var client = scope.ServiceProvider.GetRequiredService<ISharedSessionClient>();
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            limit.CancelAfter(WebLimits.SharedRevokeRetryTimeout);
            return await client.RevokeAsync(principal, held, limit.Token);
        }
        catch (Exception exception) when (!IsStopping(exception, stoppingToken))
        {
            LogRetryFailed(logger, exception.GetType().Name);
            return SharedRevokeOutcome.Failed;
        }
    }

    private static bool IsStopping(Exception exception, CancellationToken stoppingToken) =>
        exception is OperationCanceledException && stoppingToken.IsCancellationRequested;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Shared session revoke retry pass failed ({ExceptionType})")]
    private static partial void LogPassFailed(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Shared session revoke retry failed ({ExceptionType})")]
    private static partial void LogRetryFailed(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Shared session revoke retry stopped after {Attempts} failed attempts")]
    private static partial void LogGaveUp(ILogger logger, int attempts);
}
