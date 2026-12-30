// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging;
using SharpVault.Dtos;
using SharpVault.Dtos.Settings;
using SharpVault.UI.Shared.Services.Auth;

namespace SharpVault.UI.Shared.Services.Clients;

public sealed class AdminSettingsApiClient(
    HttpClient httpClient,
    IApiAccessTokenProvider tokenProvider,
    AuthenticationStateProvider authenticationStateProvider,
    ISessionValidator sessionValidator,
    ILogger<AdminSettingsApiClient> logger) : ApiClientBase(httpClient, tokenProvider, authenticationStateProvider, sessionValidator, logger), IAdminSettingsApiClient
{
    public Task<ApiResponse<OrganisationSettingsDto>> GetAsync(CancellationToken cancellationToken) =>
        GetAsync<OrganisationSettingsDto>(ApiRoutes.AdminSettings, cancellationToken);

    public Task<ApiResponse<OrganisationSettingsDto>> UpdateAsync(UpdateOrganisationSettingsRequestDto request, string concurrencyToken, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(concurrencyToken);
        return PutAsync<UpdateOrganisationSettingsRequestDto, OrganisationSettingsDto>(ApiRoutes.AdminSettings, request, concurrencyToken, cancellationToken);
    }
}
