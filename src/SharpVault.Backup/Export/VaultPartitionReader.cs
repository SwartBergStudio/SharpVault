// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Data.Tables;

namespace SharpVault.Backup.Export;

public sealed class VaultPartitionReader(TableClient vaults)
{
    public const int MaxAttempts = 5;

    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);
    private static readonly string[] RowKeyOnly = ["RowKey"];

    public async Task<IReadOnlyList<TableEntity>?> ConfirmAsync(string partitionKey, IReadOnlyList<TableEntity> firstPass, CancellationToken cancellationToken)
    {
        var rows = firstPass;
        for (var attempt = 1; ; attempt++)
        {
            if (await IsStableAsync(partitionKey, rows, cancellationToken))
            {
                return rows;
            }

            if (attempt == MaxAttempts)
            {
                return null;
            }

            await Task.Delay(RetryDelay, cancellationToken);
            rows = await CopyPartitionAsync(partitionKey, cancellationToken);
        }
    }

    private async Task<bool> IsStableAsync(string partitionKey, IReadOnlyList<TableEntity> rows, CancellationToken cancellationToken)
    {
        var expected = rows.Select(row => (row.RowKey, ETag: row.ETag.ToString())).ToList();
        var actual = new List<(string RowKey, string ETag)>(expected.Count);

        await foreach (var row in vaults.QueryAsync<TableEntity>(KeyedFilter(partitionKey), select: RowKeyOnly, cancellationToken: cancellationToken))
        {
            actual.Add((row.RowKey, row.ETag.ToString()));
        }

        return expected.SequenceEqual(actual);
    }

    private async Task<List<TableEntity>> CopyPartitionAsync(string partitionKey, CancellationToken cancellationToken)
    {
        var rows = new List<TableEntity>();
        await foreach (var row in vaults.QueryAsync<TableEntity>(KeyedFilter(partitionKey), cancellationToken: cancellationToken))
        {
            rows.Add(row);
        }

        return rows;
    }

    private static string KeyedFilter(string partitionKey) =>
        TableClient.CreateQueryFilter($"PartitionKey eq {partitionKey}");
}
