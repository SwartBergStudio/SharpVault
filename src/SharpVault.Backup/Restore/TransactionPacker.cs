// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Data.Tables;
using SharpVault.Backup.Errors;

namespace SharpVault.Backup.Restore;

internal sealed class TransactionPacker(TableClient table)
{
    private const int MaxRowsPerTransaction = 100;
    private const long MaxEstimatedBytesPerTransaction = 3_000_000;
    private const long BytesPerRowOverhead = 2048;
    private const long BinaryBytesNumerator = 4;
    private const long BinaryBytesDenominator = 3;
    private const long BytesPerStringCharacter = 2;

    private readonly List<TableTransactionAction> _batch = [];
    private readonly HashSet<string> _finishedPartitions = new(StringComparer.Ordinal);
    private readonly HashSet<string> _rowKeysInPartition = new(StringComparer.Ordinal);
    private string? _partition;
    private long _batchBytes;

    public long RowsWritten { get; private set; }

    public async Task AddAsync(TableEntity row, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (row.PartitionKey != _partition)
        {
            await StartPartitionAsync(row.PartitionKey, cancellationToken);
        }

        if (!_rowKeysInPartition.Add(row.RowKey))
        {
            throw new BackupIntegrityException();
        }

        var bytes = EstimateBytes(row);
        if (_batch.Count > 0 && (_batch.Count == MaxRowsPerTransaction || _batchBytes + bytes > MaxEstimatedBytesPerTransaction))
        {
            await FlushAsync(cancellationToken);
        }

        _batch.Add(new TableTransactionAction(TableTransactionActionType.UpsertReplace, row));
        _batchBytes += bytes;
    }

    public async Task FlushAsync(CancellationToken cancellationToken)
    {
        if (_batch.Count == 0)
        {
            return;
        }

        await table.SubmitTransactionAsync(_batch, cancellationToken);
        RowsWritten += _batch.Count;
        _batch.Clear();
        _batchBytes = 0;
    }

    private async Task StartPartitionAsync(string partitionKey, CancellationToken cancellationToken)
    {
        await FlushAsync(cancellationToken);
        if (_partition is not null)
        {
            _finishedPartitions.Add(_partition);
        }

        if (_finishedPartitions.Contains(partitionKey))
        {
            throw new BackupIntegrityException();
        }

        _partition = partitionKey;
        _rowKeysInPartition.Clear();
    }

    private static long EstimateBytes(TableEntity row)
    {
        long total = BytesPerRowOverhead;
        foreach (var property in row)
        {
            total += BytesPerStringCharacter * property.Key.Length;
            total += property.Value switch
            {
                string text => BytesPerStringCharacter * text.Length,
                byte[] binary => BinaryBytesNumerator * binary.Length / BinaryBytesDenominator + 1,
                _ => 0,
            };
        }

        return total;
    }
}
