// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Azure.Data.Tables;
using SharpVault.Backup.Crypto;
using SharpVault.Backup.Errors;
using SharpVault.Backup.Files;
using SharpVault.Backup.Format;
using SharpVault.Infrastructure.Storage;

namespace SharpVault.Backup.Export;

public sealed class BackupCommand(TableServiceClient tableService)
{
    public async Task RunAsync(string directory, byte[] masterKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(masterKey);

        var stopwatch = Stopwatch.StartNew();
        var backupId = Guid.NewGuid();
        var startedAt = DateTimeOffset.UtcNow;
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, BackupMessages.BackupStarted, backupId, startedAt));

        using var keys = BackupCrypto.DeriveKeys(masterKey, backupId);
        using var writer = new BackupFileWriter(directory, backupId, keys);
        try
        {
            await CopyEverythingAsync(directory, writer, keys, backupId, startedAt, cancellationToken);
        }
        catch (BackupRefusedException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new BackupIncompleteException(exception);
        }

        Console.WriteLine(string.Format(
            CultureInfo.InvariantCulture,
            BackupMessages.BackupCompleted,
            backupId,
            DateTimeOffset.UtcNow,
            stopwatch.Elapsed.TotalSeconds,
            BackupReport.KeyIdsText(writer.KeyIds)));
    }

    private async Task CopyEverythingAsync(
        string directory,
        BackupFileWriter writer,
        BackupKeySet keys,
        Guid backupId,
        DateTimeOffset startedAt,
        CancellationToken cancellationToken)
    {
        var transfers = new TransferQuiescence(tableService.GetTableClient(TableNames.TransferJobs));
        var startStatus = await transfers.CaptureAsync(cancellationToken);
        RequireQuiet(startStatus, BackupMessages.TransferActive);

        await CopyTablesAsync(writer, cancellationToken);

        var endStatus = await transfers.CaptureAsync(cancellationToken);
        RequireQuiet(endStatus, BackupMessages.TransferActive);
        if (!startStatus.SequenceEqual(endStatus))
        {
            throw new BackupFailedException(BackupMessages.TransferChanged);
        }

        WriteManifest(directory, BuildManifest(backupId, startedAt, writer), keys);
    }

    private async Task CopyTablesAsync(BackupFileWriter writer, CancellationToken cancellationToken)
    {
        foreach (var tableName in TablePlan.IncludedTables)
        {
            var table = tableService.GetTableClient(tableName);
            writer.BeginTable(tableName);
            if (tableName == TableNames.Vaults)
            {
                await CopyVaultsAsync(table, writer, cancellationToken);
            }
            else
            {
                await foreach (var row in table.QueryAsync<TableEntity>(cancellationToken: cancellationToken))
                {
                    writer.AddRow(row);
                }
            }

            writer.EndTable();
            BackupReport.PrintTable(writer.Tables[^1]);
        }
    }

    private static async Task CopyVaultsAsync(TableClient vaults, BackupFileWriter writer, CancellationToken cancellationToken)
    {
        var reader = new VaultPartitionReader(vaults);
        var partition = new List<TableEntity>();
        var busyPartitions = 0;

        await foreach (var row in vaults.QueryAsync<TableEntity>(cancellationToken: cancellationToken))
        {
            if (partition.Count > 0 && partition[0].PartitionKey != row.PartitionKey)
            {
                busyPartitions += await WriteStablePartitionAsync(reader, writer, partition, cancellationToken) ? 0 : 1;
                partition.Clear();
            }

            partition.Add(row);
        }

        if (partition.Count > 0)
        {
            busyPartitions += await WriteStablePartitionAsync(reader, writer, partition, cancellationToken) ? 0 : 1;
        }

        if (busyPartitions > 0)
        {
            throw new BackupFailedException(string.Format(CultureInfo.InvariantCulture, BackupMessages.BusyPartitions, busyPartitions));
        }
    }

    private static async Task<bool> WriteStablePartitionAsync(
        VaultPartitionReader reader,
        BackupFileWriter writer,
        List<TableEntity> partition,
        CancellationToken cancellationToken)
    {
        var stable = await reader.ConfirmAsync(partition[0].PartitionKey, partition, cancellationToken);
        if (stable is null)
        {
            return false;
        }

        foreach (var row in stable)
        {
            writer.AddRow(row);
        }

        return true;
    }

    private static void WriteManifest(string directory, BackupManifest manifest, BackupKeySet keys)
    {
        var manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest, BackupJson.Options);
        BackupFileStore.WriteNew(BackupPaths.ResolveFixedFile(directory, BackupFormat.ManifestFileName), manifestBytes);

        var signature = Encoding.ASCII.GetBytes(BackupCrypto.SignManifest(keys, manifestBytes));
        BackupFileStore.WriteNew(BackupPaths.ResolveFixedFile(directory, BackupFormat.SignatureFileName), signature);
    }

    private BackupManifest BuildManifest(Guid backupId, DateTimeOffset startedAt, BackupFileWriter writer) => new()
    {
        FormatVersion = BackupFormat.Version,
        BackupId = backupId,
        StartedAt = startedAt,
        CompletedAt = DateTimeOffset.UtcNow,
        SourceHost = tableService.Uri.Host,
        ExcludedTables = [.. TablePlan.ExcludedTables],
        KeyIds = writer.KeyIds,
        Tables = writer.Tables,
    };

    private static void RequireQuiet(IReadOnlyList<TransferJobStatus> statuses, string message)
    {
        if (!TransferQuiescence.AllQuiet(statuses))
        {
            throw new BackupFailedException(message);
        }
    }

}
