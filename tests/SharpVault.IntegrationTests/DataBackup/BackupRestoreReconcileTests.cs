// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Data.Tables;
using SharpVault.Domain.Sharing;
using SharpVault.Infrastructure.Storage;
using SharpVault.Infrastructure.Vaults;
using SharpVault.IntegrationTests.DataBackup.Factories;
using SharpVault.IntegrationTests.DataBackup.Support;

namespace SharpVault.IntegrationTests.DataBackup;

[Trait("Category", "Security")]
[Collection(nameof(BackupStorageGroup))]
public sealed class BackupRestoreReconcileTests(BackupStorageFixture fixture) : BackupStorageTest(fixture)
{
    private const string InboxColumnOwner = "OwnerId";
    private const string InboxColumnItem = "ItemId";
    private const string InboxColumnKind = "ItemKind";
    private const string InboxColumnSharedAt = "SharedAt";
    private const string FiledFolderKeyColumn = "FiledFolderKey";
    private const string GrantRecipientColumn = "RecipientId";
    private const string GrantItemColumn = "ItemId";
    private const string GrantKindColumn = "ItemKind";
    private const string GrantedAtColumn = "GrantedAt";

    [Fact]
    public async Task Restore_InboxRowWithoutGrant_IsDropped()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var owner = Guid.NewGuid();
        var recipient = Guid.NewGuid();
        var item = Guid.NewGuid();
        await Storage.AddAsync(TableNames.ShareInbox, InboxRow(owner, recipient, item, DateTimeOffset.UtcNow), cancellationToken);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        await Storage.ResetAsync(cancellationToken);
        using var restore = new RestoreHarness(Storage);

        await restore.RunAsync(folder, harness.MasterKey, cancellationToken);

        Assert.Equal(0, await RestoreStorage.CountAsync(Storage, TableNames.ShareInbox, cancellationToken));
    }

    [Fact]
    public async Task Restore_GrantWithoutInboxRow_GetsOne()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var owner = Guid.NewGuid();
        var recipient = Guid.NewGuid();
        var item = Guid.NewGuid();
        var grantedAt = new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.Zero);
        await Storage.AddAsync(TableNames.Vaults, GrantRow(owner, recipient, item, grantedAt), cancellationToken);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        await Storage.ResetAsync(cancellationToken);
        using var restore = new RestoreHarness(Storage);

        await restore.RunAsync(folder, harness.MasterKey, cancellationToken);

        var inbox = await Storage.GetAsync(TableNames.ShareInbox, recipient.ToString("D"), InboxRowKey(owner, item), cancellationToken);
        Assert.Equal(owner.ToString("D"), inbox.GetString(InboxColumnOwner));
        Assert.Equal(nameof(ShareItemKind.Secret), inbox.GetString(InboxColumnKind));
        Assert.Equal(item.ToString("D"), inbox.GetString(InboxColumnItem));
        Assert.Equal(grantedAt, inbox.GetDateTimeOffset(InboxColumnSharedAt));
        Assert.Null(inbox.GetString(FiledFolderKeyColumn));
        Assert.Equal(1, await RestoreStorage.CountAsync(Storage, TableNames.ShareInbox, cancellationToken));
    }

    private static TableEntity InboxRow(Guid owner, Guid recipient, Guid item, DateTimeOffset sharedAt) =>
        new(recipient.ToString("D"), InboxRowKey(owner, item))
        {
            [InboxColumnOwner] = owner.ToString("D"),
            [InboxColumnKind] = nameof(ShareItemKind.Secret),
            [InboxColumnItem] = item.ToString("D"),
            [InboxColumnSharedAt] = sharedAt,
        };

    private static TableEntity GrantRow(Guid owner, Guid recipient, Guid item, DateTimeOffset grantedAt) =>
        new(owner.ToString("D"), VaultKeys.GrantByRecipientRowKey(recipient, ShareItemKind.Secret, item))
        {
            [GrantRecipientColumn] = recipient.ToString("D"),
            [GrantItemColumn] = item.ToString("D"),
            [GrantKindColumn] = nameof(ShareItemKind.Secret),
            [GrantedAtColumn] = grantedAt,
        };

    private static string InboxRowKey(Guid owner, Guid item) =>
        owner.ToString("N") + "_" + VaultKeys.KindCode(ShareItemKind.Secret) + "_" + item.ToString("N");
}
