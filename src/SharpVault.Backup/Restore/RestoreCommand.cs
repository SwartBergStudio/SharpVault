// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Diagnostics;
using System.Globalization;
using Azure.Data.Tables;
using SharpVault.Backup.Errors;
using SharpVault.Backup.Format;
using SharpVault.Backup.Verify;
using SharpVault.Infrastructure.Storage;

namespace SharpVault.Backup.Restore;

public sealed class RestoreCommand(TableServiceClient tableService)
{
    public async Task RunAsync(string directory, byte[] masterKey, bool confirmRollback, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(masterKey);

        using var backup = BackupVerifier.Verify(directory, masterKey, cancellationToken);
        PrintRollbackWarning(backup.Manifest);
        if (!confirmRollback)
        {
            throw new BackupRefusedException(BackupMessages.RollbackNotConfirmed);
        }

        var stopwatch = Stopwatch.StartNew();
        var backupId = backup.Manifest.BackupId;
        var maintenance = tableService.GetTableClient(TableNames.Maintenance);
        var startedAt = await BeginAsync(backupId, maintenance, cancellationToken);
        try
        {
            await WriteEverythingAsync(backup, cancellationToken);
            await RestoreAuditRow.WriteAsync(
                tableService.GetTableClient(TableNames.AuditLog),
                backupId,
                startedAt,
                string.Format(CultureInfo.InvariantCulture, BackupMessages.RestoredReason, backupId, backup.Manifest.StartedAt, backup.Manifest.CompletedAt),
                cancellationToken);
            await RestoreMarker.CompleteAsync(maintenance, backupId, startedAt, cancellationToken);
        }
        catch (Exception exception)
        {
            throw new BackupFailedException(string.Format(CultureInfo.InvariantCulture, BackupMessages.RestoreStopped, exception.GetType().FullName));
        }

        Console.WriteLine(string.Format(
            CultureInfo.InvariantCulture,
            BackupMessages.RestoreCompleted,
            backupId,
            DateTimeOffset.UtcNow,
            stopwatch.Elapsed.TotalSeconds));
    }

    private static void PrintRollbackWarning(BackupManifest manifest)
    {
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, BackupMessages.VerifyStarted, manifest.BackupId, manifest.StartedAt, manifest.CompletedAt));
        Console.WriteLine(BackupMessages.RollbackWarning);
    }

    private async Task<DateTimeOffset> BeginAsync(Guid backupId, TableClient maintenance, CancellationToken cancellationToken)
    {
        var marker = await RestoreMarker.ReadAsync(maintenance, cancellationToken);
        if (marker is not null)
        {
            RestoreMarker.RequireResumable(marker, backupId);
            Console.WriteLine(BackupMessages.RestoreResumed);
            return marker.StartedAt;
        }

        await RestoreTables.RequireEmptyAsync(tableService, cancellationToken);
        var startedAt = DateTimeOffset.UtcNow;
        await tableService.CreateTableIfNotExistsAsync(TableNames.Maintenance, cancellationToken);
        await RestoreMarker.InsertAsync(maintenance, backupId, startedAt, cancellationToken);
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, BackupMessages.RestoreStarted, backupId, startedAt));

        return startedAt;
    }

    private async Task WriteEverythingAsync(VerifiedBackup backup, CancellationToken cancellationToken)
    {
        foreach (var tableName in TablePlan.IncludedTables)
        {
            await tableService.CreateTableIfNotExistsAsync(tableName, cancellationToken);
            var table = tableService.GetTableClient(tableName);
            if (tableName == TableNames.ShareInbox)
            {
                var outcome = await ShareInboxReconciler.WriteAsync(backup, table, cancellationToken);
                Console.WriteLine(string.Format(CultureInfo.InvariantCulture, BackupMessages.InboxReconciled, outcome.Kept, outcome.Dropped, outcome.Added));
            }
            else
            {
                var written = await WriteTableAsync(backup, tableName, table, cancellationToken);
                Console.WriteLine(string.Format(CultureInfo.InvariantCulture, BackupMessages.RestoredTable, tableName, written));
            }
        }
    }

    private static async Task<long> WriteTableAsync(VerifiedBackup backup, string tableName, TableClient table, CancellationToken cancellationToken)
    {
        var packer = new TransactionPacker(table);
        foreach (var file in RestoreTables.FilesOf(backup, tableName))
        {
            foreach (var row in backup.ReadRows(file))
            {
                await packer.AddAsync(row, cancellationToken);
            }
        }

        await packer.FlushAsync(cancellationToken);

        return packer.RowsWritten;
    }
}
