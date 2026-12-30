// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using Azure;
using Azure.Data.Tables;

namespace SharpVault.Infrastructure.Storage;

/// <summary>
/// Conditional writes that recognise their own committed result. When the SDK resends a write whose reply was lost,
/// the second attempt fails its condition although the first one was saved.
/// Cancellation stops a write before it is sent, never while it is in flight, so the caller always learns the outcome.
/// </summary>
internal static class RecoverableWrites
{
    public const string WriteIdColumn = nameof(IWriteStamped.WriteId);

    /// <summary>A well-formed ETag that matches no row, for a row that was saved and then changed by another writer.</summary>
    public const string SupersededETag = "W/\"datetime'1601-01-01T00%3A00%3A00.0000000Z'\"";

    private const int NotFoundStatus = 404;
    private const int ConflictStatus = 409;
    private const int PreconditionFailedStatus = 412;
    private const int ReadParallelism = 16;
    private const string WriteIdFormat = "N";
    private const string RowKeyColumn = "RowKey";
    private const string UnsupportedEntityMessage = "The entity type cannot carry a write id.";

    private static readonly string[] ProofColumns = [RowKeyColumn, WriteIdColumn];
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan RecoveryTimeout = TimeSpan.FromSeconds(10);

    public static string NewWriteId() => Guid.NewGuid().ToString(WriteIdFormat);

    public static async Task<IReadOnlyList<string?>> SubmitRecoverableAsync(
        this TableClient table,
        IReadOnlyList<TableTransactionAction> actions,
        CancellationToken cancellationToken,
        Func<string, string?>? movedRowKeyOf = null)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(actions);

        var writeId = NewWriteId();
        foreach (var action in actions.Where(IsWrite))
        {
            Stamp(action.Entity, writeId);
        }

        cancellationToken.ThrowIfCancellationRequested();
        using var sending = new CancellationTokenSource(SendTimeout);
        var attempt = new WriteAttempt();
        try
        {
            using var scope = attempt.Track();
            var response = await table.SubmitTransactionAsync(actions, sending.Token);
            return [.. response.Value.Select(item => item.Headers.ETag?.ToString())];
        }
        catch (TableTransactionFailedException exception) when (attempt.WasResent && IsConditionFailure(exception.Status))
        {
            if (await FindCommittedAsync(table, actions, writeId, movedRowKeyOf) is { } etags)
            {
                return etags;
            }

            throw;
        }
    }

    public static Task<string?> AddRecoverableAsync<TEntity>(this TableClient table, TEntity entity, CancellationToken cancellationToken)
        where TEntity : class, ITableEntity, IWriteStamped
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(entity);

        var action = new TableTransactionAction(TableTransactionActionType.Add, entity);
        return SendRecoverableAsync(table, entity, action, token => table.AddEntityAsync(entity, token), cancellationToken);
    }

    public static Task<string?> ReplaceRecoverableAsync<TEntity>(
        this TableClient table,
        TEntity entity,
        ETag etag,
        CancellationToken cancellationToken)
        where TEntity : class, ITableEntity, IWriteStamped
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(entity);

        var action = new TableTransactionAction(TableTransactionActionType.UpdateReplace, entity, etag);
        return SendRecoverableAsync(
            table,
            entity,
            action,
            token => table.UpdateEntityAsync(entity, etag, TableUpdateMode.Replace, token),
            cancellationToken);
    }

    private static async Task<string?> SendRecoverableAsync<TEntity>(
        TableClient table,
        TEntity entity,
        TableTransactionAction action,
        Func<CancellationToken, Task<Response>> send,
        CancellationToken cancellationToken)
        where TEntity : class, ITableEntity, IWriteStamped
    {
        var writeId = NewWriteId();
        entity.WriteId = writeId;
        cancellationToken.ThrowIfCancellationRequested();
        using var sending = new CancellationTokenSource(SendTimeout);
        var attempt = new WriteAttempt();
        try
        {
            using var scope = attempt.Track();
            var response = await send(sending.Token);
            return response.Headers.ETag?.ToString();
        }
        catch (RequestFailedException exception) when (attempt.WasResent && IsConditionFailure(exception.Status))
        {
            if (await FindCommittedAsync(table, [action], writeId, movedRowKeyOf: null) is { } etags)
            {
                return etags[0];
            }

            throw;
        }
    }

    private static async Task<IReadOnlyList<string?>?> FindCommittedAsync(
        TableClient table,
        IReadOnlyList<TableTransactionAction> actions,
        string writeId,
        Func<string, string?>? movedRowKeyOf)
    {
        using var timeout = new CancellationTokenSource(RecoveryTimeout);
        try
        {
            var written = Enumerable.Range(0, actions.Count).Where(index => IsWrite(actions[index])).ToList();
            if (written.Count == 0)
            {
                return await AreAllGoneAsync(table, actions, movedRowKeyOf, timeout.Token) ? new string?[actions.Count] : null;
            }

            var rows = await ReadRowsAsync(table, [.. written.Select(index => (index, KeyOf(actions[index])))], timeout.Token);
            if (!rows.Values.Any(row => IsOurs(row, writeId)))
            {
                return null;
            }

            var etags = new string?[actions.Count];
            foreach (var (index, row) in rows)
            {
                etags[index] = IsOurs(row, writeId) ? row!.ETag.ToString() : SupersededETag;
            }

            return etags;
        }
        catch (Exception exception) when (exception is RequestFailedException or OperationCanceledException or AggregateException)
        {
            return null;
        }
    }

    private static async Task<bool> AreAllGoneAsync(
        TableClient table,
        IReadOnlyList<TableTransactionAction> actions,
        Func<string, string?>? movedRowKeyOf,
        CancellationToken cancellationToken)
    {
        var deleted = actions.Select(KeyOf).ToList();
        var moved = deleted
            .Select(key => (key.PartitionKey, RowKey: movedRowKeyOf?.Invoke(key.RowKey)))
            .Where(key => key.RowKey is not null)
            .Select(key => new RowAddress(key.PartitionKey, key.RowKey!));
        var rows = await ReadRowsAsync(table, [.. deleted.Concat(moved).Select((key, index) => (index, key))], cancellationToken);
        return rows.Values.All(row => row is null);
    }

    private static RowAddress KeyOf(TableTransactionAction action) => new(action.Entity.PartitionKey, action.Entity.RowKey);

    private static async Task<IReadOnlyDictionary<int, TableEntity?>> ReadRowsAsync(
        TableClient table,
        IReadOnlyList<(int Index, RowAddress Key)> keys,
        CancellationToken cancellationToken)
    {
        var rows = new ConcurrentDictionary<int, TableEntity?>();
        var options = new ParallelOptions { MaxDegreeOfParallelism = ReadParallelism, CancellationToken = cancellationToken };
        await Parallel.ForEachAsync(keys, options, async (item, token) =>
        {
            var response = await table.GetEntityIfExistsAsync<TableEntity>(item.Key.PartitionKey, item.Key.RowKey, ProofColumns, token);
            rows[item.Index] = response.HasValue ? response.Value : null;
        });

        return rows;
    }

    private static bool IsOurs(TableEntity? row, string writeId) =>
        row is not null && string.Equals(row.GetString(WriteIdColumn), writeId, StringComparison.Ordinal);

    private static bool IsWrite(TableTransactionAction action) => action.ActionType != TableTransactionActionType.Delete;

    private static bool IsConditionFailure(int status) => status is NotFoundStatus or ConflictStatus or PreconditionFailedStatus;

    private static void Stamp(ITableEntity entity, string writeId)
    {
        switch (entity)
        {
            case IWriteStamped stamped:
                stamped.WriteId = writeId;
                break;
            case TableEntity row:
                row[WriteIdColumn] = writeId;
                break;
            default:
                throw new ArgumentException(UnsupportedEntityMessage, nameof(entity));
        }
    }

    private sealed record RowAddress(string PartitionKey, string RowKey);
}
