// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Dtos.Audit;

namespace SharpVault.UI.Shared.Services.Clients;

public interface IAuditApiClient
{
    Task<ApiResponse<AuditPageDto>> SearchAsync(DateOnly from, DateOnly to, Guid? userId, string? eventType, string? continuationToken, CancellationToken cancellationToken);

    Task<ApiResponse<AuditExportDto>> ExportAsync(DateOnly from, DateOnly to, Guid? userId, string? eventType, CancellationToken cancellationToken);
}
