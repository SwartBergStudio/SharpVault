// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using Azure;
using Azure.Data.Tables;
using SharpVault.Backup.Errors;
using SharpVault.Infrastructure.Storage;

namespace SharpVault.Backup.Restore;

internal static class RestoreMarker
{
    public static async Task<RestoreMarkerTableEntity?> ReadAsync(TableClient maintenance, CancellationToken cancellationToken)
    {
        var marker = await maintenance.GetEntityIfExistsAsync<RestoreMarkerTableEntity>(
            RestoreMarkerKeys.PartitionKey,
            RestoreMarkerKeys.RowKey,
            cancellationToken: cancellationToken);

        return marker.HasValue ? marker.Value : null;
    }

    public static void RequireResumable(RestoreMarkerTableEntity marker, Guid backupId)
    {
        ArgumentNullException.ThrowIfNull(marker);

        if (marker.CompletedAt is not null)
        {
            throw new BackupRefusedException(BackupMessages.AlreadyRestored);
        }

        if (marker.BackupId != Format(backupId))
        {
            throw new BackupRefusedException(BackupMessages.OtherRestoreUnfinished);
        }
    }

    public static async Task InsertAsync(TableClient maintenance, Guid backupId, DateTimeOffset startedAt, CancellationToken cancellationToken)
    {
        var entity = NewEntity(backupId, startedAt);
        var attempt = new WriteAttempt();
        try
        {
            using var scope = attempt.Track();
            await maintenance.AddEntityAsync(entity, cancellationToken);
        }
        catch (RequestFailedException exception) when (exception.Status == (int)HttpStatusCode.Conflict)
        {
            if (!attempt.WasResent || !await IsOwnIncompleteMarkerAsync(maintenance, backupId, cancellationToken))
            {
                throw new BackupRefusedException(BackupMessages.RestoreAlreadyStarted);
            }
        }
    }

    public static async Task CompleteAsync(TableClient maintenance, Guid backupId, DateTimeOffset startedAt, CancellationToken cancellationToken)
    {
        var entity = NewEntity(backupId, startedAt);
        entity.CompletedAt = DateTimeOffset.UtcNow;
        await maintenance.UpsertEntityAsync(entity, TableUpdateMode.Replace, cancellationToken);
    }

    private static async Task<bool> IsOwnIncompleteMarkerAsync(TableClient maintenance, Guid backupId, CancellationToken cancellationToken)
    {
        var marker = await ReadAsync(maintenance, cancellationToken);

        return marker is { CompletedAt: null } && marker.BackupId == Format(backupId);
    }

    private static RestoreMarkerTableEntity NewEntity(Guid backupId, DateTimeOffset startedAt) => new()
    {
        PartitionKey = RestoreMarkerKeys.PartitionKey,
        RowKey = RestoreMarkerKeys.RowKey,
        BackupId = Format(backupId),
        StartedAt = startedAt,
    };

    private static string Format(Guid backupId) => backupId.ToString("D", CultureInfo.InvariantCulture);
}
