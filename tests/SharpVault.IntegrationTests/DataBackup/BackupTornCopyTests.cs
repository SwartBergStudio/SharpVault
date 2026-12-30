// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using Azure.Data.Tables;
using SharpVault.Backup;
using SharpVault.Backup.Export;
using SharpVault.Backup.Errors;
using SharpVault.Backup.Format;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.DataBackup.Factories;
using SharpVault.IntegrationTests.DataBackup.Support;

namespace SharpVault.IntegrationTests.DataBackup;

[Trait("Category", "Security")]
[Collection(nameof(BackupStorageGroup))]
public sealed class BackupTornCopyTests(BackupStorageFixture fixture) : BackupStorageTest(fixture)
{
    private const string BigPartition = "owner-big";
    private const string BusyPartition = "owner-busy";
    private const int BigPartitionRows = 2100;
    private const int TablePageSize = 1000;
    private const int BigPartitionPages = (BigPartitionRows + TablePageSize - 1) / TablePageSize;
    private const int BusyPartitionRows = 5;
    private const string ChurnRowPrefix = "s_churn";

    [Fact]
    public async Task Backup_VaultPartitionChangedDuringPassOne_RecopiesIt()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await Storage.AddManyAsync(TableNames.Vaults, Enumerable.Range(1, BigPartitionRows).Select(number => BackupSeed.Row(BigPartition, SecretRowKey(number))), cancellationToken);
        using var harness = new BackupHarness(Storage);
        var recycled = false;
        harness.Probe.OnRequest(async request =>
        {
            if (!recycled && request.IsRowKeyCheckFor(TableNames.Vaults, BigPartition))
            {
                recycled = true;
                await Storage.DeleteAsync(TableNames.Vaults, BigPartition, SecretRowKey(1), cancellationToken);
                await Storage.AddAsync(TableNames.Vaults, BackupSeed.Row(BigPartition, RecycledRowKey(1)), cancellationToken);
            }
        });

        var folder = await harness.RunBackupAsync(cancellationToken);
        using var backup = harness.Verify(folder);
        var rowKeys = BackupHarness.ReadTable(backup, TableNames.Vaults).Select(row => row.RowKey).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(BigPartitionRows, rowKeys.Count);
        Assert.Contains(RecycledRowKey(1), rowKeys);
        Assert.DoesNotContain(SecretRowKey(1), rowKeys);
        Assert.Equal(2 * BigPartitionPages, harness.Probe.Requests.Count(request => request.IsRowKeyCheckFor(TableNames.Vaults, BigPartition)));
    }

    [Fact]
    public async Task Backup_PartitionNeverStable_FailsAfterFiveAttempts()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await Storage.AddManyAsync(TableNames.Vaults, Enumerable.Range(1, BusyPartitionRows).Select(number => BackupSeed.Row(BusyPartition, SecretRowKey(number))), cancellationToken);
        using var harness = new BackupHarness(Storage);
        harness.Probe.OnRequest(async request =>
        {
            if (request.IsRowKeyCheckFor(TableNames.Vaults, BusyPartition))
            {
                await Storage.AddAsync(TableNames.Vaults, BackupSeed.Row(BusyPartition, ChurnRowPrefix + Guid.NewGuid().ToString("N")), cancellationToken);
            }
        });

        var exception = await Assert.ThrowsAsync<BackupIncompleteException>(() => harness.RunBackupAsync(cancellationToken));

        var failure = Assert.IsType<BackupFailedException>(exception.InnerException);
        Assert.Equal(string.Format(CultureInfo.InvariantCulture, BackupMessages.BusyPartitions, 1), failure.Message);
        Assert.Equal(VaultPartitionReader.MaxAttempts, harness.Probe.Requests.Count(request => request.IsRowKeyCheckFor(TableNames.Vaults, BusyPartition)));
        Assert.False(File.Exists(Path.Combine(harness.OutputPath, BackupFormat.ManifestFileName)));
    }

    [Fact]
    [Trait("Category", "Performance")]
    public async Task Backup_StableVault_MakesOnePassTwoQueryPerPartition()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await BackupSeed.SeedBasicAsync(Storage, cancellationToken);
        await Storage.AddAsync(TableNames.Vaults, BackupSeed.Row("owner-b", "s_three"), cancellationToken);
        await Storage.AddAsync(TableNames.Vaults, BackupSeed.Row("owner-c", "s_four"), cancellationToken);
        using var harness = new BackupHarness(Storage);

        await harness.RunBackupAsync(cancellationToken);

        var requests = harness.Probe.Requests;
        var scans = requests.Where(request => request.IsQuery && request.Filter is null && request.Select is null).Select(request => request.Table).ToList();
        Assert.Equal(TablePlan.IncludedTables.Order(StringComparer.Ordinal), scans.Order(StringComparer.Ordinal));
        Assert.Equal(3, requests.Count(request => request.IsQuery && request.Table == TableNames.Vaults && request.Select == "RowKey"));
        Assert.Equal(2, requests.Count(request => request.IsQuery && request.Table == TableNames.TransferJobs && request.Filter is not null));
        Assert.Equal(TablePlan.IncludedTables.Count + 2 + 3, requests.Count(request => request.IsQuery));
        Assert.DoesNotContain(requests, request => request.IsQuery && request.Filter is null && request.Select is not null);
    }

    private static string SecretRowKey(int number) => BackupSeed.SecretRowPrefix + number.ToString("D6", CultureInfo.InvariantCulture);

    private static string RecycledRowKey(int number) => BackupSeed.RecycledRowPrefix + number.ToString("D6", CultureInfo.InvariantCulture);
}
