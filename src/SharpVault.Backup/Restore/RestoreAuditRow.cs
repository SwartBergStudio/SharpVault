// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net;
using Azure;
using Azure.Data.Tables;
using SharpVault.Domain.Audit;
using SharpVault.Infrastructure.Audit;

namespace SharpVault.Backup.Restore;

internal static class RestoreAuditRow
{
    public static async Task WriteAsync(TableClient auditLog, Guid backupId, DateTimeOffset occurredAt, string reason, CancellationToken cancellationToken)
    {
        var entity = new AuditLogTableEntity
        {
            PartitionKey = AuditKeys.PartitionKey(occurredAt),
            RowKey = AuditKeys.RowKey(occurredAt, backupId),
            EventType = nameof(AuditEventType.DataRestored),
            ActorId = AuditActors.System.ToString("D"),
            TargetId = backupId.ToString("D"),
            OccurredAt = occurredAt,
            Reason = reason,
        };

        try
        {
            await auditLog.AddEntityAsync(entity, cancellationToken);
        }
        catch (RequestFailedException exception) when (exception.Status == (int)HttpStatusCode.Conflict)
        {
        }
    }
}
