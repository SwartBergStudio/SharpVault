// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Data.Tables;
using SharpVault.Infrastructure.Storage;

namespace SharpVault.IntegrationTests.DataBackup.Support;

public static class RestoreStorage
{
    private const string CompletedAtColumn = "CompletedAt";
    private const string BackupIdColumn = "BackupId";
    private const string StartedAtColumn = "StartedAt";

    public static async Task<int> CountAsync(BackupStorage storage, string table, CancellationToken cancellationToken)
    {
        var count = 0;
        await foreach (var _ in storage.Table(table).QueryAsync<TableEntity>(select: ["PartitionKey"], cancellationToken: cancellationToken))
        {
            count++;
        }

        return count;
    }

    public static async Task<int> CountEventAsync(BackupStorage storage, string eventType, CancellationToken cancellationToken)
    {
        var filter = TableClient.CreateQueryFilter($"EventType eq {eventType}");
        var count = 0;
        await foreach (var _ in storage.Table(TableNames.AuditLog).QueryAsync<TableEntity>(filter, cancellationToken: cancellationToken))
        {
            count++;
        }

        return count;
    }

    public static async Task<TableEntity?> MarkerAsync(BackupStorage storage, CancellationToken cancellationToken)
    {
        var response = await storage.Table(TableNames.Maintenance).GetEntityIfExistsAsync<TableEntity>(
            RestoreMarkerKeys.PartitionKey,
            RestoreMarkerKeys.RowKey,
            cancellationToken: cancellationToken);
        return response.HasValue ? response.Value : null;
    }

    public static TableEntity MarkerFor(Guid backupId, bool completed)
    {
        var marker = new TableEntity(RestoreMarkerKeys.PartitionKey, RestoreMarkerKeys.RowKey)
        {
            [BackupIdColumn] = backupId.ToString("D"),
            [StartedAtColumn] = DateTimeOffset.UtcNow,
        };
        if (completed)
        {
            marker[CompletedAtColumn] = DateTimeOffset.UtcNow;
        }

        return marker;
    }
}
