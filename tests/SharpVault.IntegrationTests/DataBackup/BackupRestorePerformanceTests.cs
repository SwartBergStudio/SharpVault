// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Diagnostics;
using System.Globalization;
using Azure.Data.Tables;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.DataBackup.Factories;
using SharpVault.IntegrationTests.DataBackup.Support;

namespace SharpVault.IntegrationTests.DataBackup;

[Trait("Category", "Performance")]
[Collection(nameof(BackupStorageGroup))]
public sealed class BackupRestorePerformanceTests(BackupStorageFixture fixture) : BackupStorageTest(fixture)
{
    private const int BulkPartitions = 10;
    private const int RowsPerPartition = 1000;
    private const string BulkPartitionPrefix = "bulk-";
    private const string CeilPartition = "ceil";
    private const string BulkRowPrefix = "row-";
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task BackupVerifyRestore_TenThousandRows_UnderSixtySeconds()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        for (var partition = 0; partition < BulkPartitions; partition++)
        {
            await Storage.AddManyAsync(TableNames.Settings, BulkRows(partition), cancellationToken);
        }

        var stopwatch = Stopwatch.StartNew();
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        using var verified = harness.Verify(folder);
        Assert.Equal(BulkPartitions * RowsPerPartition, verified.Manifest.Tables.Single(table => table.Name == TableNames.Settings).Rows);

        await Storage.ResetAsync(cancellationToken);
        using var restore = new RestoreHarness(Storage);
        await restore.RunAsync(folder, harness.MasterKey, cancellationToken);
        stopwatch.Stop();

        Assert.True(stopwatch.Elapsed < Budget, $"Backup, verify and restore took {stopwatch.Elapsed}, over the {Budget} budget.");
        Assert.Equal(BulkPartitions * RowsPerPartition, await RestoreStorage.CountAsync(Storage, TableNames.Settings, cancellationToken));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(100, 1)]
    [InlineData(101, 2)]
    [InlineData(250, 3)]
    public async Task Restore_Partition_UsesCeilRowsOverHundredTransactions(int rows, int expectedTransactions)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await Storage.AddManyAsync(
            TableNames.Settings,
            Enumerable.Range(0, rows).Select(index => BackupSeed.Row(CeilPartition, BulkRowPrefix + index.ToString("D4", CultureInfo.InvariantCulture))),
            cancellationToken);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        await Storage.ResetAsync(cancellationToken);
        using var restore = new RestoreHarness(Storage);

        await restore.RunAsync(folder, harness.MasterKey, cancellationToken);

        Assert.Equal(expectedTransactions, restore.Batches);
        Assert.Equal(rows, await RestoreStorage.CountAsync(Storage, TableNames.Settings, cancellationToken));
    }

    private static IEnumerable<TableEntity> BulkRows(int partition) =>
        Enumerable.Range(0, RowsPerPartition).Select(index => BackupSeed.Row(BulkPartitionPrefix + partition.ToString("D2", CultureInfo.InvariantCulture), BulkRowPrefix + index.ToString("D4", CultureInfo.InvariantCulture)));
}
