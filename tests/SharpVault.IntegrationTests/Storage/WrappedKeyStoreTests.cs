// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure;
using Azure.Data.Tables;
using SharpVault.Application.Common.Exceptions;
using SharpVault.Application.Common.Models;
using SharpVault.Domain.Encryption;
using SharpVault.Infrastructure.Storage;
using SharpVault.Infrastructure.Vaults;
using SharpVault.IntegrationTests.ApiTests;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;

namespace SharpVault.IntegrationTests.Storage;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class WrappedKeyStoreTests(ApiTestFactory factory) : BaseIntegrationTest(factory)
{
    private const string OldKeyId = "https://kv.test/keys/kek/v1";
    private const string CurrentKeyId = "https://kv.test/keys/kek/v2";
    private const string Algorithm = "test-A256GCM";
    private const int PageSize = 100;
    private const string KeptColumn = "Name";
    private const string DataKeyIdColumn = "DataKeyId";
    private const string DataKeyAlgorithmColumn = "DataKeyAlgorithm";
    private const string WrappedKeyColumn = "WrappedDataKey";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private TableWrappedKeyStore Store => new(Factory.StorageAdminClient);

    private TableClient Vaults => GetTableClient(TableNames.Vaults);

    [Fact]
    public async Task WrappedKeyStore_ListStale_ReturnsOnlyKeyRowsOfTheOwner()
    {
        var owner = Guid.NewGuid();
        var other = Guid.NewGuid();
        var secret = Guid.NewGuid();
        var recycled = Guid.NewGuid();
        await InsertKeyRowAsync(owner, VaultKeys.KeyRingRowKey, OldKeyId);
        await InsertKeyRowAsync(owner, VaultKeys.SecretRowKey(secret, recycled: false), OldKeyId);
        await InsertKeyRowAsync(owner, VaultKeys.SecretRowKey(recycled, recycled: true), OldKeyId);
        await InsertKeyRowAsync(owner, VaultKeys.SecretRowKey(Guid.NewGuid(), recycled: false), CurrentKeyId);
        await InsertKeyRowAsync(owner, VaultKeys.StagingRangeStart(Guid.NewGuid()) + "s_" + Guid.NewGuid().ToString("N"), OldKeyId);
        await InsertKeyRowAsync(owner, VaultKeys.VersionRowKey(secret, Guid.NewGuid()), OldKeyId);
        await InsertKeyRowAsync(owner, VaultKeys.FolderRowKey(Guid.NewGuid(), recycled: false), OldKeyId);
        await InsertKeyRowAsync(other, VaultKeys.SecretRowKey(Guid.NewGuid(), recycled: false), OldKeyId);

        var page = await Store.ListStaleAsync(owner, CurrentKeyId, null, Token);

        var returned = page.Rows.Select(row => $"{row.Kind}:{row.ItemId}:{row.Key.KeyId}").OrderBy(text => text, StringComparer.Ordinal).ToList();
        var expected = new List<string> { $"KeyRing::{OldKeyId}", $"Secret:{secret}:{OldKeyId}", $"RecycledSecret:{recycled}:{OldKeyId}" }.OrderBy(text => text, StringComparer.Ordinal).ToList();
        Assert.Equal(string.Join("\n", expected), string.Join("\n", returned));
        Assert.All(page.Rows, row => Assert.False(string.IsNullOrEmpty(row.ETag)));
    }

    [Fact]
    public async Task WrappedKeyStore_ListStale_PagesBeyondOneHundred()
    {
        var owner = Guid.NewGuid();
        var expected = new HashSet<Guid>();
        for (var index = 0; index < 250; index++)
        {
            var id = Guid.NewGuid();
            expected.Add(id);
            await InsertKeyRowAsync(owner, VaultKeys.SecretRowKey(id, recycled: false), OldKeyId);
        }

        var seen = new HashSet<Guid>();
        string? token = null;
        var pages = 0;
        do
        {
            var page = await Store.ListStaleAsync(owner, CurrentKeyId, token, Token);
            Assert.True(page.Rows.Count <= PageSize);
            foreach (var row in page.Rows)
            {
                seen.Add(row.ItemId ?? Guid.Empty);
            }

            token = page.ContinuationToken;
            pages++;
        }
        while (token is not null);

        Assert.Equal(expected.Count, seen.Count);
        Assert.True(seen.SetEquals(expected));
        Assert.True(pages >= 3);
    }

    [Fact]
    public async Task WrappedKeyStore_Replace_ChangesOnlyTheThreeKeyColumnsAndTheWriteId()
    {
        var owner = Guid.NewGuid();
        var id = Guid.NewGuid();
        var rowKey = VaultKeys.SecretRowKey(id, recycled: false);
        await InsertKeyRowAsync(owner, rowKey, OldKeyId, extra: new Dictionary<string, object> { [KeptColumn] = "keep-me", ["Revision"] = 7 });
        var before = await Vaults.GetEntityAsync<TableEntity>(VaultKeys.PartitionKey(owner), rowKey, cancellationToken: Token);
        var stale = (await Store.ListStaleAsync(owner, CurrentKeyId, null, Token)).Rows.Single();
        var replacement = new WrappedDataKey(CurrentKeyId, Algorithm, [1, 2, 3, 4, 5, 6, 7, 8]);

        var write = await Store.ReplaceWrappedKeyAsync(owner, stale, replacement, Token);

        Assert.Equal(StoreWriteResult.Written, write);
        var after = await Vaults.GetEntityAsync<TableEntity>(VaultKeys.PartitionKey(owner), rowKey, cancellationToken: Token);
        Assert.Equal(CurrentKeyId, after.Value[DataKeyIdColumn]);
        Assert.Equal(Algorithm, after.Value[DataKeyAlgorithmColumn]);
        Assert.Equal(replacement.Value, after.Value[WrappedKeyColumn]);
        Assert.Equal("keep-me", after.Value[KeptColumn]);
        Assert.Equal(7, after.Value["Revision"]);
        Assert.Equal(before.Value.Keys.Append("WriteId").OrderBy(key => key, StringComparer.Ordinal), after.Value.Keys.OrderBy(key => key, StringComparer.Ordinal));
    }

    [Fact]
    public async Task WrappedKeyStore_Replace_StaleEtagIsConflictAndMissingRowIsNotFound()
    {
        var owner = Guid.NewGuid();
        var rowKey = VaultKeys.SecretRowKey(Guid.NewGuid(), recycled: false);
        await InsertKeyRowAsync(owner, rowKey, OldKeyId);
        var stale = (await Store.ListStaleAsync(owner, CurrentKeyId, null, Token)).Rows.Single();
        await Vaults.UpdateEntityAsync(
            new TableEntity(VaultKeys.PartitionKey(owner), rowKey) { [KeptColumn] = "edited by the owner" },
            ETag.All,
            TableUpdateMode.Merge,
            Token);
        var replacement = new WrappedDataKey(CurrentKeyId, Algorithm, [9, 9, 9]);

        var conflict = await Store.ReplaceWrappedKeyAsync(owner, stale, replacement, Token);
        var missing = await Store.ReplaceWrappedKeyAsync(
            owner,
            stale with { Kind = WrappedKeyRowKind.Secret, ItemId = Guid.NewGuid() },
            replacement,
            Token);

        Assert.Equal(StoreWriteResult.Conflict, conflict);
        Assert.Equal(StoreWriteResult.NotFound, missing);
        var row = await Vaults.GetEntityAsync<TableEntity>(VaultKeys.PartitionKey(owner), rowKey, cancellationToken: Token);
        Assert.Equal(OldKeyId, row.Value[DataKeyIdColumn]);
        Assert.Equal("edited by the owner", row.Value[KeptColumn]);
    }

    [Fact]
    public async Task WrappedKeyStore_ListStale_MalformedContinuationToken_Throws()
    {
        var owner = Guid.NewGuid();
        await InsertKeyRowAsync(owner, VaultKeys.SecretRowKey(Guid.NewGuid(), recycled: false), OldKeyId);

        await Assert.ThrowsAsync<InvalidContinuationTokenException>(() =>
            Store.ListStaleAsync(owner, CurrentKeyId, "not-a-token", Token));
    }

    [Fact]
    public async Task WrappedKeyStore_RowWithoutDataKeyId_IsNotListed()
    {
        var owner = Guid.NewGuid();
        var id = Guid.NewGuid();
        var rowKey = VaultKeys.SecretRowKey(id, recycled: false);
        await Vaults.AddEntityAsync(new TableEntity(VaultKeys.PartitionKey(owner), rowKey)
        {
            [KeptColumn] = "no key columns at all",
        }, Token);

        var page = await Store.ListStaleAsync(owner, CurrentKeyId, null, Token);

        Assert.Empty(page.Rows);
        Assert.Null(page.ContinuationToken);
    }

    private async Task InsertKeyRowAsync(Guid owner, string rowKey, string keyId, IDictionary<string, object>? extra = null)
    {
        var entity = new TableEntity(VaultKeys.PartitionKey(owner), rowKey)
        {
            [DataKeyIdColumn] = keyId,
            [DataKeyAlgorithmColumn] = Algorithm,
            [WrappedKeyColumn] = new byte[] { 1, 2, 3, 4 },
        };
        if (extra is not null)
        {
            foreach (var pair in extra)
            {
                entity[pair.Key] = pair.Value;
            }
        }

        await Vaults.AddEntityAsync(entity, Token);
    }
}
