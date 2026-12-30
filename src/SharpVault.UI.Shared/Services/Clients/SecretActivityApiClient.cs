// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging;
using SharpVault.Dtos;
using SharpVault.Dtos.Audit;
using SharpVault.UI.Shared.Services.Auth;

namespace SharpVault.UI.Shared.Services.Clients;

public sealed class SecretActivityApiClient(
    HttpClient httpClient,
    IApiAccessTokenProvider tokenProvider,
    AuthenticationStateProvider authenticationStateProvider,
    ISessionValidator sessionValidator,
    ILogger<SecretActivityApiClient> logger) : ApiClientBase(httpClient, tokenProvider, authenticationStateProvider, sessionValidator, logger), ISecretActivityApiClient
{
    public Task<ApiResponse<SecretActivityPageDto>> ListAsync(Guid secretId, string? continuationToken, CancellationToken cancellationToken)
    {
        var route = ApiRoutes.VaultSecretActivity.Bind("secretId", secretId);
        return GetAsync<SecretActivityPageDto>(AppendContinuation(route, continuationToken), cancellationToken);
    }

    private static string AppendContinuation(string route, string? continuationToken) =>
        string.IsNullOrWhiteSpace(continuationToken)
            ? route
            : $"{route}?{ApiQuery.ContinuationToken}={Uri.EscapeDataString(continuationToken)}";
}
