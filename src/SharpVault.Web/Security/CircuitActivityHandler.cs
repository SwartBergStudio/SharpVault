// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.Extensions.Logging;
using SharpVault.UI.Shared.Services.Auth;
using SharpVault.UI.Shared.Services.Idle;

namespace SharpVault.Web.Security;

public sealed partial class CircuitActivityHandler(
    CircuitActivityTracker tracker,
    AuthenticationStateProvider authentication,
    ISharedSessionClient shared,
    ISessionRevocationStore revocations,
    IdleTimeoutState idleTimeout,
    PendingSharedRevocations pendingRevocations,
    ILogger<CircuitActivityHandler> logger) : CircuitHandler
{
    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(Func<CircuitInboundActivityContext, Task> next) =>
        context =>
        {
            tracker.Touch();
            return next(context);
        };

    public override async Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        try
        {
            var principal = (await authentication.GetAuthenticationStateAsync()).User;
            if (principal.Identity?.IsAuthenticated != true || !SessionRevalidator.TryReadSession(principal, out var sessionId, out var expiresAt))
            {
                return;
            }

            tracker.Bind(sessionId, expiresAt);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(WebLimits.CircuitOpenCheckTimeout);
            var check = await CheckOrEndIdleAsync(principal, sessionId, limit.Token, cancellationToken);
            if (check is not null)
            {
                await EndIfNotActiveAsync(check, principal, sessionId, limit.Token);
            }
        }
        catch (Exception exception)
        {
            LogOpenCheckFailed(logger, exception.GetType().Name);
        }
    }

    private async Task<SharedSessionCheck?> CheckOrEndIdleAsync(
        ClaimsPrincipal principal,
        string sessionId,
        CancellationToken checkToken,
        CancellationToken cancellationToken)
    {
        try
        {
            return await shared.CheckAsync(principal, checkToken);
        }
        catch (Exception exception) when (IsPastIdleLimit())
        {
            LogOpenCheckFailed(logger, exception.GetType().Name);
            await revocations.RevokeAsync(sessionId, cancellationToken);
            await pendingRevocations.RevokeOrQueueAsync(shared, principal, checkToken);
            return null;
        }
    }

    private async Task EndIfNotActiveAsync(SharedSessionCheck check, ClaimsPrincipal principal, string sessionId, CancellationToken cancellationToken)
    {
        if (check.IdleLockTimeout is { } timeout)
        {
            await idleTimeout.ApplyAsync(timeout);
        }

        if (IsPastIdleLimit())
        {
            await revocations.RevokeAsync(sessionId, cancellationToken);
            await pendingRevocations.RevokeOrQueueAsync(shared, principal, cancellationToken);
            return;
        }

        if (check.State == SharedSessionState.Ended)
        {
            await revocations.RevokeAsync(sessionId, cancellationToken);
        }
    }

    private bool IsPastIdleLimit() => tracker.IdleFor >= SessionRevalidator.ServerIdleLimit(idleTimeout.Timeout);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Shared session check on circuit open failed ({ExceptionType})")]
    private static partial void LogOpenCheckFailed(ILogger logger, string exceptionType);
}
