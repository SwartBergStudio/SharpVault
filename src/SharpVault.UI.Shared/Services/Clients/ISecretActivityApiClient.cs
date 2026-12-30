// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Dtos.Audit;

namespace SharpVault.UI.Shared.Services.Clients;

public interface ISecretActivityApiClient
{
    Task<ApiResponse<SecretActivityPageDto>> ListAsync(Guid secretId, string? continuationToken, CancellationToken cancellationToken);
}
