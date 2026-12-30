// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Common.Diagnostics;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Domain.Audit;

namespace SharpVault.Infrastructure.Audit;

public sealed class MeteredAuditLog(IAuditLog inner, SharpVaultMetrics metrics) : IAuditLog
{
    public async Task AppendAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);

        try
        {
            await inner.AppendAsync(entry, cancellationToken);
        }
        catch (Exception)
        {
            metrics.AuditEntryFailed(entry.EventType);
            throw;
        }

        metrics.AuditEntryWritten(entry.EventType);
    }
}
