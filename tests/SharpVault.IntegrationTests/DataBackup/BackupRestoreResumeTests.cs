// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Core;
using Azure.Data.Tables;
using SharpVault.Backup.Errors;
using SharpVault.Domain.Audit;
using SharpVault.Domain.Sharing;
using SharpVault.Infrastructure.Storage;
using SharpVault.Infrastructure.Vaults;
using SharpVault.IntegrationTests.DataBackup.Factories;
using SharpVault.IntegrationTests.DataBackup.Support;
using SharpVault.IntegrationTests.Storage;

namespace SharpVault.IntegrationTests.DataBackup;

[Trait("Category", "Security")]
[Collection(nameof(BackupStorageGroup))]
public sealed class BackupRestoreResumeTests(BackupStorageFixture fixture) : BackupStorageTest(fixture)
{
    private const string BulkPartition = "owner-bulk";
    private const int BulkRows = 250;
    private const int FirstTransactionRows = 100;
    private const string Interrupted = "The restore was interrupted by the test.";
    private const string Owner = "owner";

    [Fact]
    public async Task Restore_InterruptedMidPartitionThenRerun_EndsWithExactlyTheBackupRows()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await Storage.AddManyAsync(TableNames.Vaults, BulkVaultRows(), cancellationToken);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        await Storage.ResetAsync(cancellationToken);
        using var interrupted = new RestoreHarness(Storage);
        var batches = 0;
        interrupted.Probe.OnRequest(request =>
        {
            if (IsBatch(request) && Interlocked.Increment(ref batches) == 2)
            {
                throw new IOException(Interrupted);
            }

            return Task.CompletedTask;
        });

        await Assert.ThrowsAsync<BackupFailedException>(() => interrupted.RunAsync(folder, harness.MasterKey, cancellationToken));

        Assert.Equal(FirstTransactionRows, await RestoreStorage.CountAsync(Storage, TableNames.Vaults, cancellationToken));
        var stopped = await RestoreStorage.MarkerAsync(Storage, cancellationToken);
        Assert.False(stopped!.ContainsKey("CompletedAt"));

        using var rerun = new RestoreHarness(Storage);
        await rerun.RunAsync(folder, harness.MasterKey, cancellationToken);

        Assert.Equal(BulkRows, await RestoreStorage.CountAsync(Storage, TableNames.Vaults, cancellationToken));
        Assert.True((await RestoreStorage.MarkerAsync(Storage, cancellationToken))!.ContainsKey("CompletedAt"));
        Assert.Equal(1, await RestoreStorage.CountEventAsync(Storage, nameof(AuditEventType.DataRestored), cancellationToken));
    }

    [Fact]
    public async Task Restore_InterruptedAfterShareInboxReconciled_ResumeKeepsOneInboxRow()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var owner = Guid.NewGuid();
        var recipient = Guid.NewGuid();
        var item = Guid.NewGuid();
        await Storage.AddAsync(TableNames.Vaults, GrantRow(owner, recipient, item), cancellationToken);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        await Storage.ResetAsync(cancellationToken);
        using var interrupted = new RestoreHarness(Storage);
        var auditWrites = 0;
        interrupted.Probe.OnRequest(request =>
        {
            if (request.Method == HttpMethod.Post.Method && request.Table == TableNames.AuditLog && Interlocked.Increment(ref auditWrites) == 1)
            {
                throw new IOException(Interrupted);
            }

            return Task.CompletedTask;
        });

        await Assert.ThrowsAsync<BackupFailedException>(() => interrupted.RunAsync(folder, harness.MasterKey, cancellationToken));

        Assert.Equal(1, await RestoreStorage.CountAsync(Storage, TableNames.ShareInbox, cancellationToken));
        Assert.False((await RestoreStorage.MarkerAsync(Storage, cancellationToken))!.ContainsKey("CompletedAt"));

        using var rerun = new RestoreHarness(Storage);
        await rerun.RunAsync(folder, harness.MasterKey, cancellationToken);

        Assert.Equal(1, await RestoreStorage.CountAsync(Storage, TableNames.ShareInbox, cancellationToken));
        Assert.Equal(1, await RestoreStorage.CountEventAsync(Storage, nameof(AuditEventType.DataRestored), cancellationToken));
    }

    [Fact]
    public async Task Restore_LostReplyOnMarkerInsert_CompletesWithOneMarker()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await BackupSeed.SeedBasicAsync(Storage, cancellationToken);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        await Storage.ResetAsync(cancellationToken);
        using var transport = new LostReplyTransport();
        var posts = 0;
        transport.LoseNextReply(RequestMethod.Post, commit: true, when: () => Interlocked.Increment(ref posts) == 2);
        using var restore = new RestoreHarness(Storage, transport);

        await restore.RunAsync(folder, harness.MasterKey, cancellationToken);

        Assert.True(transport.Fired);
        Assert.True((await RestoreStorage.MarkerAsync(Storage, cancellationToken))!.ContainsKey("CompletedAt"));
        Assert.Equal(1, await RestoreStorage.CountAsync(Storage, TableNames.Maintenance, cancellationToken));
        Assert.Equal(1, await RestoreStorage.CountEventAsync(Storage, nameof(AuditEventType.DataRestored), cancellationToken));
    }

    [Fact]
    public async Task Restore_DataFileChangedAfterVerifyAndBeforeWrite_RefusedAndMarkerStaysIncomplete()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await Storage.AddAsync(TableNames.Settings, BackupSeed.Row("settings-only", "one"), cancellationToken);
        await Storage.AddAsync(TableNames.Vaults, BackupSeed.Row(Owner, "s_one", "key-1"), cancellationToken);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        string vaultsFile;
        using (var verified = harness.Verify(folder))
        {
            vaultsFile = RestoreHarness.DataFilePath(folder, verified, TableNames.Vaults);
        }

        await Storage.ResetAsync(cancellationToken);
        using var restore = new RestoreHarness(Storage);
        var batches = 0;
        restore.Probe.OnRequest(async request =>
        {
            if (IsBatch(request) && Interlocked.Increment(ref batches) == 1)
            {
                await RestoreHarness.FlipLastByteAsync(vaultsFile, cancellationToken);
            }
        });

        await Assert.ThrowsAsync<BackupFailedException>(() => restore.RunAsync(folder, harness.MasterKey, cancellationToken));

        var marker = await RestoreStorage.MarkerAsync(Storage, cancellationToken);
        Assert.NotNull(marker);
        Assert.False(marker.ContainsKey("CompletedAt"));
        Assert.Equal(0, await RestoreStorage.CountAsync(Storage, TableNames.Vaults, cancellationToken));
        Assert.Equal(1, await RestoreStorage.CountAsync(Storage, TableNames.Settings, cancellationToken));
    }

    private static bool IsBatch(BackupRequest request) => request.Method == HttpMethod.Post.Method && request.Table == "$batch";

    private static IEnumerable<TableEntity> BulkVaultRows() =>
        Enumerable.Range(0, BulkRows).Select(index => BackupSeed.Row(BulkPartition, $"s_{index:D4}", "key-1"));

    private static TableEntity GrantRow(Guid owner, Guid recipient, Guid item) =>
        new(owner.ToString("D"), VaultKeys.GrantByRecipientRowKey(recipient, ShareItemKind.Secret, item))
        {
            ["RecipientId"] = recipient.ToString("D"),
            ["ItemId"] = item.ToString("D"),
            ["ItemKind"] = nameof(ShareItemKind.Secret),
            ["GrantedAt"] = new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.Zero),
        };
}
