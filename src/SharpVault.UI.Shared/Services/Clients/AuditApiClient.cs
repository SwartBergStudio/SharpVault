// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging;
using SharpVault.Dtos;
using SharpVault.Dtos.Audit;
using SharpVault.UI.Shared.Services.Auth;

namespace SharpVault.UI.Shared.Services.Clients;

public sealed class AuditApiClient(
    HttpClient httpClient,
    IApiAccessTokenProvider tokenProvider,
    AuthenticationStateProvider authenticationStateProvider,
    ISessionValidator sessionValidator,
    ILogger<AuditApiClient> logger) : ApiClientBase(httpClient, tokenProvider, authenticationStateProvider, sessionValidator, logger), IAuditApiClient
{
    public Task<ApiResponse<AuditPageDto>> SearchAsync(DateOnly from, DateOnly to, Guid? userId, string? eventType, string? continuationToken, CancellationToken cancellationToken)
    {
        var query = AuditQueryString.WithContinuation(AuditQueryString.Build(from, to, userId, eventType), continuationToken);
        return GetAsync<AuditPageDto>($"{ApiRoutes.AdminAudit}?{query}", cancellationToken);
    }

    public Task<ApiResponse<AuditExportDto>> ExportAsync(DateOnly from, DateOnly to, Guid? userId, string? eventType, CancellationToken cancellationToken)
    {
        var query = AuditQueryString.Build(from, to, userId, eventType);
        return PostAsync<AuditExportDto>($"{ApiRoutes.AdminAuditExport}?{query}", null, cancellationToken);
    }
}
