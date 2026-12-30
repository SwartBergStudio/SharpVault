// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Security.Claims;
using Microsoft.Extensions.Options;
using SharpVault.Application.Common.Diagnostics;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Authentication.Identity;

namespace SharpVault.Api.RateLimiting;

public sealed partial class SharedRevealLimitFilter(
    IRevealQuotaStore quotaStore,
    RevealTurns turns,
    IOptions<VaultRateLimitOptions> options,
    TimeProvider timeProvider,
    SharpVaultMetrics metrics,
    ILogger<SharedRevealLimitFilter> logger) : IEndpointFilter
{
    private const string StoreUnavailableTitle = "The reveal limit could not be checked. Try again.";

    private static readonly TimeSpan BusyRetryDelay = TimeSpan.FromSeconds(1);

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var settings = options.Value;
        if (!settings.SharedReveals)
        {
            return await next(context);
        }

        var httpContext = context.HttpContext;
        if (!TryReadUserId(httpContext.User, out var userId))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var cancellationToken = httpContext.RequestAborted;
        RevealQuotaDecision decision;
        try
        {
            decision = await ConsumeAsync(userId, settings.RevealsPerMinute, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            metrics.RevealLimitStoreFailed();
            LogStoreFailed(logger, exception.GetType().Name);
            return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: StoreUnavailableTitle);
        }

        if (decision.Allowed)
        {
            return await next(context);
        }

        metrics.RevealLimitRejected();
        var retryAfterSeconds = (int)Math.Ceiling(decision.RetryAfter.TotalSeconds);
        httpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
        return Results.StatusCode(StatusCodes.Status429TooManyRequests);
    }

    private async Task<RevealQuotaDecision> ConsumeAsync(Guid userId, int limit, CancellationToken cancellationToken)
    {
        using var turn = await turns.WaitAsync(userId, cancellationToken);
        return turn.IsAcquired
            ? await quotaStore.TryConsumeAsync(userId, timeProvider.GetUtcNow(), limit, cancellationToken)
            : new RevealQuotaDecision(false, BusyRetryDelay);
    }

    private static bool TryReadUserId(ClaimsPrincipal user, out Guid userId) =>
        Guid.TryParse(user.FindFirst(EntraClaimTypes.ObjectId)?.Value, out userId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Shared reveal limit check failed ({ExceptionType})")]
    private static partial void LogStoreFailed(ILogger logger, string exceptionType);
}
