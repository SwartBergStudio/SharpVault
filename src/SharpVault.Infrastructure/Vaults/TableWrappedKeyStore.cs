// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure;
using Azure.Data.Tables;
using SharpVault.Application.Common.Exceptions;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Domain.Encryption;
using SharpVault.Infrastructure.Storage;

namespace SharpVault.Infrastructure.Vaults;

public sealed class TableWrappedKeyStore(TableServiceClient tableServiceClient) : IWrappedKeyStore
{
    private const int BadRequestStatus = 400;
    private const int NotFoundStatus = 404;
    private const int PreconditionFailedStatus = 412;
    private const int PageSize = 100;
    private const string GuidFormat = "N";

    private static readonly string[] KeyColumns =
    [
        nameof(SecretTableEntity.DataKeyId),
        nameof(SecretTableEntity.DataKeyAlgorithm),
        nameof(SecretTableEntity.WrappedDataKey),
    ];

    private static readonly string[] StaleColumns = [nameof(TableEntity.RowKey), .. KeyColumns];

    private static readonly string SecretUpperBound = VaultKeys.UpperBound(VaultKeys.SecretPrefix);
    private static readonly string RecycledSecretUpperBound = VaultKeys.UpperBound(VaultKeys.RecycledSecretPrefix);

    private readonly TableClient _table = tableServiceClient.GetTableClient(TableNames.Vaults);

    public async Task<WrappedKeyPage> ListStaleAsync(Guid ownerId, string currentKeyId, string? continuationToken, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(currentKeyId);

        var storageToken = ParseToken(continuationToken);
        var filter = StaleFilter(VaultKeys.PartitionKey(ownerId), currentKeyId);

        try
        {
            return await ReadPageAsync(filter, storageToken, cancellationToken);
        }
        catch (RequestFailedException exception) when (storageToken is not null && exception.Status == BadRequestStatus)
        {
            throw new InvalidContinuationTokenException(exception);
        }
    }

    public async Task<StoreWriteResult> ReplaceWrappedKeyAsync(Guid ownerId, WrappedKeyRow row, WrappedDataKey key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentException.ThrowIfNullOrEmpty(row.ETag);

        var entity = new TableEntity(VaultKeys.PartitionKey(ownerId), RowKeyOf(row))
        {
            [nameof(SecretTableEntity.DataKeyId)] = key.KeyId,
            [nameof(SecretTableEntity.DataKeyAlgorithm)] = key.Algorithm,
            [nameof(SecretTableEntity.WrappedDataKey)] = key.Value,
            [RecoverableWrites.WriteIdColumn] = RecoverableWrites.NewWriteId(),
        };

        try
        {
            await _table.UpdateEntityAsync(entity, new ETag(row.ETag), TableUpdateMode.Merge, cancellationToken);
            return StoreWriteResult.Written;
        }
        catch (RequestFailedException exception) when (exception.Status == PreconditionFailedStatus)
        {
            return StoreWriteResult.Conflict;
        }
        catch (RequestFailedException exception) when (exception.Status == NotFoundStatus)
        {
            return StoreWriteResult.NotFound;
        }
    }

    private async Task<WrappedKeyPage> ReadPageAsync(string filter, string? storageToken, CancellationToken cancellationToken)
    {
        await foreach (var page in _table
            .QueryAsync<TableEntity>(filter, maxPerPage: PageSize, select: StaleColumns, cancellationToken: cancellationToken)
            .AsPages(storageToken)
            .WithCancellation(cancellationToken))
        {
            if (page.Values.Count > 0)
            {
                var next = page.ContinuationToken is null ? null : ContinuationTokens.ForStorage(page.ContinuationToken);
                return new WrappedKeyPage(page.Values.Select(ToRow).ToList(), next);
            }
        }

        return new WrappedKeyPage([], null);
    }

    private static string StaleFilter(string partitionKey, string currentKeyId) =>
        TableClient.CreateQueryFilter(
            $"PartitionKey eq {partitionKey} and ((RowKey eq {VaultKeys.KeyRingRowKey}) or (RowKey ge {VaultKeys.SecretPrefix} and RowKey lt {SecretUpperBound}) or (RowKey ge {VaultKeys.RecycledSecretPrefix} and RowKey lt {RecycledSecretUpperBound})) and DataKeyId ne {currentKeyId}");

    private static WrappedKeyRow ToRow(TableEntity entity)
    {
        var (kind, itemId) = KindOf(entity.RowKey);
        var key = new WrappedDataKey(
            entity.GetString(nameof(SecretTableEntity.DataKeyId)) ?? string.Empty,
            entity.GetString(nameof(SecretTableEntity.DataKeyAlgorithm)) ?? string.Empty,
            entity.GetBinary(nameof(SecretTableEntity.WrappedDataKey)) ?? []);

        return new WrappedKeyRow(kind, itemId, key, entity.ETag.ToString());
    }

    private static (WrappedKeyRowKind Kind, Guid? ItemId) KindOf(string rowKey)
    {
        if (rowKey == VaultKeys.KeyRingRowKey)
        {
            return (WrappedKeyRowKind.KeyRing, null);
        }

        if (rowKey.StartsWith(VaultKeys.RecycledSecretPrefix, StringComparison.Ordinal))
        {
            return (WrappedKeyRowKind.RecycledSecret, ParseId(rowKey[VaultKeys.RecycledSecretPrefix.Length..]));
        }

        if (rowKey.StartsWith(VaultKeys.SecretPrefix, StringComparison.Ordinal))
        {
            return (WrappedKeyRowKind.Secret, ParseId(rowKey[VaultKeys.SecretPrefix.Length..]));
        }

        throw new InvalidDataException("A wrapped key row has an unknown key.");
    }

    private static string RowKeyOf(WrappedKeyRow row) => row.Kind switch
    {
        WrappedKeyRowKind.KeyRing => VaultKeys.KeyRingRowKey,
        WrappedKeyRowKind.Secret => VaultKeys.SecretRowKey(RequireItemId(row), recycled: false),
        WrappedKeyRowKind.RecycledSecret => VaultKeys.SecretRowKey(RequireItemId(row), recycled: true),
        _ => throw new ArgumentOutOfRangeException(nameof(row)),
    };

    private static Guid RequireItemId(WrappedKeyRow row) =>
        row.ItemId ?? throw new ArgumentException("A secret wrapped key row needs its secret id.", nameof(row));

    private static string? ParseToken(string? continuationToken)
    {
        if (continuationToken is null)
        {
            return null;
        }

        return ContinuationTokens.TryGetStorageToken(continuationToken, out var storageToken)
            ? storageToken
            : throw new InvalidContinuationTokenException();
    }

    private static Guid ParseId(string text) =>
        Guid.TryParseExact(text, GuidFormat, out var id) ? id : throw new InvalidDataException("A wrapped key row key does not hold an id.");
}
