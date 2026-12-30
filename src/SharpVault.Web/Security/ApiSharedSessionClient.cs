// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using SharpVault.Dtos;
using SharpVault.Dtos.Users;
using SharpVault.UI.Shared.Services.Auth;
using SharpVault.UI.Shared.Services.Clients;

namespace SharpVault.Web.Security;

public sealed partial class ApiSharedSessionClient(
    HttpClient httpClient,
    IApiAccessTokenProvider tokenProvider,
    ILogger<ApiSharedSessionClient> logger) : ISharedSessionClient
{
    private const string BearerScheme = "Bearer";
    private const long MaxUnixSeconds = 253402300799;

    private static readonly TimeSpan HeldTokenRenewalTimeout = TimeSpan.FromSeconds(1);

    public async Task<SharedSessionCheck> CheckAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        if (!TryReadReference(principal, out var body))
        {
            LogMalformedClaims(logger);
            return SharedSessionCheck.Unknown;
        }

        try
        {
            var token = await tokenProvider.GetAccessTokenAsync(principal, cancellationToken).WaitAsync(cancellationToken);
            if (token is not { Kind: ApiAccessTokenKind.Bearer, Value: not null })
            {
                LogNoBearerToken(logger);
                return SharedSessionCheck.Unknown;
            }

            using var request = BuildRequest(HttpMethod.Post, ApiRoutes.MeSessionCheck, body, token.Value, principal);
            using var response = await httpClient.SendAsync(request, cancellationToken);
            return await ReadCheckAsync(response, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            LogCheckFailed(logger, exception.GetType().Name);
            return SharedSessionCheck.Unknown;
        }
    }

    public async Task<SharedRevokeOutcome> RevokeAsync(ClaimsPrincipal principal, HeldAccessToken held, CancellationToken cancellationToken)
    {
        if (!TryReadReference(principal, out var body))
        {
            return SharedRevokeOutcome.NotNeeded;
        }

        try
        {
            await RenewHeldTokenAsync(principal, held, cancellationToken);
            if (held.Value is null)
            {
                LogNoBearerToken(logger);
                return SharedRevokeOutcome.Failed;
            }

            using var request = BuildRequest(HttpMethod.Post, ApiRoutes.MeSessionRevoke, body, held.Value, principal);
            using var response = await httpClient.SendAsync(request, cancellationToken);
            return ReadRevokeOutcome(response.StatusCode);
        }
        catch (Exception exception)
        {
            LogRevokeFailed(logger, exception.GetType().Name);
            return SharedRevokeOutcome.Failed;
        }
    }

    private async Task RenewHeldTokenAsync(ClaimsPrincipal principal, HeldAccessToken held, CancellationToken cancellationToken)
    {
        var patience = held.Value is null ? Timeout.InfiniteTimeSpan : HeldTokenRenewalTimeout;
        try
        {
            var token = await tokenProvider.GetAccessTokenAsync(principal, cancellationToken).WaitAsync(patience, cancellationToken);
            if (token is { Kind: ApiAccessTokenKind.Bearer, Value: not null })
            {
                held.Value = token.Value;
            }
        }
        catch (Exception exception) when (held.Value is not null && !cancellationToken.IsCancellationRequested)
        {
            LogTokenRenewalFailed(logger, exception.GetType().Name);
        }
    }

    private SharedRevokeOutcome ReadRevokeOutcome(HttpStatusCode status)
    {
        if (status is >= HttpStatusCode.OK and < HttpStatusCode.MultipleChoices)
        {
            return SharedRevokeOutcome.Revoked;
        }

        LogRevokeStatus(logger, (int)status);
        return IsRejection(status) ? SharedRevokeOutcome.Rejected : SharedRevokeOutcome.Failed;
    }

    private static bool IsRejection(HttpStatusCode status)
    {
        var code = (int)status;
        return code is >= 400 and < 500
            && status is not (HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests);
    }

    private static HttpRequestMessage BuildRequest(HttpMethod method, string route, SessionReferenceRequestDto body, string bearer, ClaimsPrincipal principal)
    {
        var request = new HttpRequestMessage(method, route.TrimStart('/'))
        {
            Content = JsonContent.Create(body, options: JsonSerializerOptions.Web),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(BearerScheme, bearer);
        request.Options.Set(ApiRequestOptions.Principal, principal);
        return request;
    }

    private async Task<SharedSessionCheck> ReadCheckAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.StatusCode == HttpStatusCode.Forbidden)
        {
            return new SharedSessionCheck(SharedSessionState.Forbidden, null);
        }

        if (response.StatusCode != HttpStatusCode.OK)
        {
            LogCheckStatus(logger, (int)response.StatusCode);
            return SharedSessionCheck.Unknown;
        }

        var status = await response.Content.ReadFromJsonAsync<SessionStatusDto>(JsonSerializerOptions.Web, cancellationToken);
        var state = status?.IsActive == true ? SharedSessionState.Active : SharedSessionState.Ended;
        return new SharedSessionCheck(state, ReadIdleLockTimeout(status));
    }

    private static TimeSpan? ReadIdleLockTimeout(SessionStatusDto? status) =>
        status?.IdleLockTimeoutSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : null;

    private static bool TryReadReference(ClaimsPrincipal principal, out SessionReferenceRequestDto body)
    {
        body = new SessionReferenceRequestDto();
        var sessionId = principal.FindFirst(SessionClaims.SessionId)?.Value;
        var expiry = principal.FindFirst(SessionClaims.ExpiresAt)?.Value;
        if (string.IsNullOrWhiteSpace(sessionId)
            || !long.TryParse(expiry, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || seconds is < 0 or > MaxUnixSeconds)
        {
            return false;
        }

        body = new SessionReferenceRequestDto
        {
            SessionId = sessionId,
            ExpiresAt = DateTimeOffset.FromUnixTimeSeconds(seconds),
        };
        return true;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Shared session check skipped: the session claims are missing or malformed")]
    private static partial void LogMalformedClaims(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Shared session check skipped: no bearer token could be acquired")]
    private static partial void LogNoBearerToken(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Shared session check failed ({ExceptionType})")]
    private static partial void LogCheckFailed(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Shared session check returned status {StatusCode}")]
    private static partial void LogCheckStatus(ILogger logger, int statusCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Shared session revoke returned status {StatusCode}")]
    private static partial void LogRevokeStatus(ILogger logger, int statusCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No new token for the shared session revoke, so the held one is used ({ExceptionType})")]
    private static partial void LogTokenRenewalFailed(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Shared session revoke failed ({ExceptionType})")]
    private static partial void LogRevokeFailed(ILogger logger, string exceptionType);
}
