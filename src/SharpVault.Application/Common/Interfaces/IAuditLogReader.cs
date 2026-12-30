// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Common.Models;

namespace SharpVault.Application.Common.Interfaces;

/// <summary>
/// Read-only access to the audit log. Writes go through <see cref="IAuditLog"/> only (AUD-1).
/// </summary>
public interface IAuditLogReader
{
    Task<AuditSearchPage> SearchAsync(
        AuditSearchCriteria criteria,
        AuditCursor? cursor,
        int pageSize,
        int maxStorageCalls,
        CancellationToken cancellationToken);

    Task<SecretAuditPage> ListForSecretAsync(
        Guid ownerId,
        Guid secretId,
        int pageSize,
        string? afterRowKey,
        CancellationToken cancellationToken);
}
