// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using Azure.Data.Tables;
using SharpVault.Backup;
using SharpVault.Backup.Errors;
using SharpVault.Domain.Audit;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.DataBackup.Factories;
using SharpVault.IntegrationTests.DataBackup.Support;

namespace SharpVault.IntegrationTests.DataBackup;

[Trait("Category", "Security")]
[Collection(nameof(BackupStorageGroup))]
public sealed class BackupRestoreSafetyTests(BackupStorageFixture fixture) : BackupStorageTest(fixture)
{
    private const string TargetPartition = "target";
    private const string OpenLinkPartition = "link";
    private const string ExistingRow = "existing";
    private const string BackupTimestampFormat = "O";

    private static readonly string[] ExcludedTables =
    [
        TableNames.OneTimeLinks,
        TableNames.DataProtectionKeys,
        TableNames.RevealCounters,
    ];

    [Fact]
    public async Task Restore_LinkOpenedAfterBackup_StaysGone()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await Storage.AddAsync(TableNames.OneTimeLinks, BackupSeed.Row(OpenLinkPartition, "link-active"), cancellationToken);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        await Storage.DeleteAsync(TableNames.OneTimeLinks, OpenLinkPartition, "link-active", cancellationToken);
        await Storage.ResetAsync(cancellationToken);
        using var restore = new RestoreHarness(Storage);

        await restore.RunAsync(folder, harness.MasterKey, cancellationToken);

        Assert.Equal(0, await RestoreStorage.CountAsync(Storage, TableNames.OneTimeLinks, cancellationToken));
    }

    [Theory]
    [InlineData(TableNames.Users)]
    [InlineData(TableNames.SecretAuditLog)]
    [InlineData(TableNames.DataProtectionKeys)]
    public async Task Restore_AnyTargetTableHasRows_RefusesAndWritesNothing(string table)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await BackupSeed.SeedBasicAsync(Storage, cancellationToken);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        await Storage.ResetAsync(cancellationToken);
        await Storage.AddAsync(table, BackupSeed.Row(TargetPartition, ExistingRow), cancellationToken);
        using var restore = new RestoreHarness(Storage);

        var refused = await Assert.ThrowsAsync<BackupRefusedException>(() => restore.RunAsync(folder, harness.MasterKey, cancellationToken));

        Assert.Contains(table, refused.Message, StringComparison.Ordinal);
        Assert.Null(await RestoreStorage.MarkerAsync(Storage, cancellationToken));
        Assert.Equal(1, await RestoreStorage.CountAsync(Storage, table, cancellationToken));
        Assert.Equal(0, await RestoreStorage.CountAsync(Storage, TableNames.Settings, cancellationToken));
    }

    [Fact]
    public async Task Restore_WithoutConfirmRollback_RefusesAndPrintsBackupTimes()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await BackupSeed.SeedBasicAsync(Storage, cancellationToken);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        using var verified = harness.Verify(folder);
        await Storage.ResetAsync(cancellationToken);
        using var restore = new RestoreHarness(Storage);
        var output = new StringWriter(CultureInfo.InvariantCulture);
        var original = Console.Out;

        try
        {
            Console.SetOut(output);
            var refused = await Assert.ThrowsAsync<BackupRefusedException>(
                () => restore.RunAsync(folder, harness.MasterKey, cancellationToken, confirmRollback: false));
            Assert.Equal(BackupMessages.RollbackNotConfirmed, refused.Message);
        }
        finally
        {
            Console.SetOut(original);
        }

        var printed = output.ToString();
        Assert.Contains(verified.Manifest.StartedAt.ToString(BackupTimestampFormat, CultureInfo.InvariantCulture), printed, StringComparison.Ordinal);
        Assert.Contains(verified.Manifest.CompletedAt.ToString(BackupTimestampFormat, CultureInfo.InvariantCulture), printed, StringComparison.Ordinal);
        Assert.Null(await RestoreStorage.MarkerAsync(Storage, cancellationToken));
        Assert.Equal(0, await RestoreStorage.CountAsync(Storage, TableNames.Users, cancellationToken));
    }

    [Fact]
    public async Task Restore_RerunTwice_WritesOneDataRestoredRow()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await BackupSeed.SeedBasicAsync(Storage, cancellationToken);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        await Storage.ResetAsync(cancellationToken);
        using var restore = new RestoreHarness(Storage);
        await restore.RunAsync(folder, harness.MasterKey, cancellationToken);

        var second = await Assert.ThrowsAsync<BackupRefusedException>(() => restore.RunAsync(folder, harness.MasterKey, cancellationToken));

        Assert.Equal(BackupMessages.AlreadyRestored, second.Message);
        Assert.Equal(1, await RestoreStorage.CountEventAsync(Storage, nameof(AuditEventType.DataRestored), cancellationToken));
        Assert.Equal(2, await RestoreStorage.CountAsync(Storage, TableNames.Settings, cancellationToken));
    }

    [Fact]
    public async Task Restore_MarkerFromAnotherBackup_RefusesAndWritesNothing()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await BackupSeed.SeedBasicAsync(Storage, cancellationToken);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        await Storage.ResetAsync(cancellationToken);
        var otherBackup = Guid.NewGuid();
        await Storage.AddAsync(TableNames.Maintenance, RestoreStorage.MarkerFor(otherBackup, completed: false), cancellationToken);
        using var restore = new RestoreHarness(Storage);

        var refused = await Assert.ThrowsAsync<BackupRefusedException>(() => restore.RunAsync(folder, harness.MasterKey, cancellationToken));

        Assert.Equal(BackupMessages.OtherRestoreUnfinished, refused.Message);
        Assert.Equal(0, await RestoreStorage.CountAsync(Storage, TableNames.Users, cancellationToken));
        var marker = await RestoreStorage.MarkerAsync(Storage, cancellationToken);
        Assert.Equal(otherBackup.ToString("D"), marker!.GetString("BackupId"));
    }

    [Fact]
    public async Task Backup_FileChangedBeforeRestore_FailsVerificationAndLeavesNoMarker()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await BackupSeed.SeedBasicAsync(Storage, cancellationToken);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        using (var verified = harness.Verify(folder))
        {
            await RestoreHarness.FlipLastByteAsync(RestoreHarness.DataFilePath(folder, verified, TableNames.Settings), cancellationToken);
        }

        await Storage.ResetAsync(cancellationToken);
        using var restore = new RestoreHarness(Storage);

        await Assert.ThrowsAsync<BackupIntegrityException>(() => restore.RunAsync(folder, harness.MasterKey, cancellationToken));

        Assert.Null(await RestoreStorage.MarkerAsync(Storage, cancellationToken));
        Assert.Equal(0, await RestoreStorage.CountAsync(Storage, TableNames.Settings, cancellationToken));
    }

    [Fact]
    public async Task Restore_NeverWritesAnExcludedTable()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await BackupSeed.SeedBasicAsync(Storage, cancellationToken);
        await Storage.AddAsync(TableNames.OneTimeLinks, BackupSeed.Row(OpenLinkPartition, "link-active"), cancellationToken);
        await Storage.AddAsync(TableNames.DataProtectionKeys, BackupSeed.Row("keys", "ring-1"), cancellationToken);
        await Storage.AddAsync(TableNames.RevealCounters, BackupSeed.Row("reveals", "owner-a"), cancellationToken);
        await Storage.AddAsync(TableNames.Maintenance, BackupSeed.Row("lease", "vault"), cancellationToken);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        await Storage.ResetAsync(cancellationToken);
        using var restore = new RestoreHarness(Storage);

        await restore.RunAsync(folder, harness.MasterKey, cancellationToken);

        foreach (var table in ExcludedTables)
        {
            Assert.Equal(0, await RestoreStorage.CountAsync(Storage, table, cancellationToken));
        }

        Assert.Equal(1, await RestoreStorage.CountAsync(Storage, TableNames.Maintenance, cancellationToken));
        Assert.NotNull(await RestoreStorage.MarkerAsync(Storage, cancellationToken));
    }
}
