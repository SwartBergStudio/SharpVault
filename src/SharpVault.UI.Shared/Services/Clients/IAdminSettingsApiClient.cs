// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Dtos.Settings;

namespace SharpVault.UI.Shared.Services.Clients;

public interface IAdminSettingsApiClient
{
    Task<ApiResponse<OrganisationSettingsDto>> GetAsync(CancellationToken cancellationToken);

    Task<ApiResponse<OrganisationSettingsDto>> UpdateAsync(UpdateOrganisationSettingsRequestDto request, string concurrencyToken, CancellationToken cancellationToken);
}
