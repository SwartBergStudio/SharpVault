// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Security.Cryptography;
using Azure;
using Azure.Data.Tables;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Infrastructure.Storage;
using SharpVault.Infrastructure.Vaults;

namespace SharpVault.Infrastructure.RateLimiting;

public sealed class TableRevealQuotaStore(TableServiceClient tableServiceClient) : IRevealQuotaStore
{
    private const int ConflictStatus = 409;
    private const int PreconditionFailedStatus = 412;
    private const int NotFoundStatus = 404;
    private const int MaxAttempts = 8;
    private const int MaxBackoffMilliseconds = 20;
    private const int PurgeWindowDays = 7;
    private const string PartitionDayFormat = "yyyyMMdd";
    private const string RowKeyMinuteFormat = "HHmm";
    private const string RowKeyGuidFormat = "N";
    private const string CountColumn = "Count";
    private const string RowKeyColumn = "RowKey";

    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);
    private static readonly RevealQuotaDecision Allowed = new(true, TimeSpan.Zero);

    private readonly TableClient _table = tableServiceClient.GetTableClient(TableNames.RevealCounters);

    public async Task<RevealQuotaDecision> TryConsumeAsync(Guid userId, DateTimeOffset now, int limit, CancellationToken cancellationToken)
    {
        var utc = now.ToUniversalTime();
        var partition = utc.ToString(PartitionDayFormat, CultureInfo.InvariantCulture);
        var rowKey = RowKeyOf(userId, utc);
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            var decision = await TryConsumeOnceAsync(partition, rowKey, limit, utc, cancellationToken);
            if (decision is not null)
            {
                return decision;
            }

            await Task.Delay(RandomNumberGenerator.GetInt32(MaxBackoffMilliseconds), cancellationToken);
        }

        return new RevealQuotaDecision(false, SecondsToNextMinute(utc));
    }

    public async Task<int> PurgeExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var removed = 0;
        var today = now.UtcDateTime.Date;
        for (var daysBack = 1; daysBack <= PurgeWindowDays; daysBack++)
        {
            var partition = today.AddDays(-daysBack).ToString(PartitionDayFormat, CultureInfo.InvariantCulture);
            removed += await PurgePartitionAsync(partition, cancellationToken);
        }

        return removed;
    }

    private async Task<RevealQuotaDecision?> TryConsumeOnceAsync(string partition, string rowKey, int limit, DateTimeOffset utc, CancellationToken cancellationToken)
    {
        var existing = await _table.GetEntityIfExistsAsync<TableEntity>(partition, rowKey, select: [CountColumn], cancellationToken: cancellationToken);
        if (existing is not { HasValue: true, Value: { } entity })
        {
            return await TryAddFirstAsync(partition, rowKey, cancellationToken);
        }

        var count = entity.GetInt32(CountColumn) ?? 0;
        if (count >= limit)
        {
            return new RevealQuotaDecision(false, SecondsToNextMinute(utc));
        }

        return await TryReplaceAsync(partition, rowKey, count + 1, entity.ETag, cancellationToken);
    }

    private async Task<RevealQuotaDecision?> TryAddFirstAsync(string partition, string rowKey, CancellationToken cancellationToken)
    {
        var row = new TableEntity(partition, rowKey) { [CountColumn] = 1 };
        try
        {
            await _table.AddEntityAsync(row, cancellationToken);
            return Allowed;
        }
        catch (RequestFailedException exception) when (exception.Status == ConflictStatus)
        {
            return null;
        }
    }

    private async Task<RevealQuotaDecision?> TryReplaceAsync(string partition, string rowKey, int count, ETag etag, CancellationToken cancellationToken)
    {
        var row = new TableEntity(partition, rowKey) { [CountColumn] = count };
        try
        {
            await _table.UpdateEntityAsync(row, etag, TableUpdateMode.Replace, cancellationToken);
            return Allowed;
        }
        catch (RequestFailedException exception) when (exception.Status is ConflictStatus or PreconditionFailedStatus)
        {
            return null;
        }
    }

    private async Task<int> PurgePartitionAsync(string partition, CancellationToken cancellationToken)
    {
        var filter = TableClient.CreateQueryFilter($"PartitionKey eq {partition}");
        var removed = 0;
        await foreach (var page in _table
            .QueryAsync<TableEntity>(filter, select: [RowKeyColumn], cancellationToken: cancellationToken)
            .AsPages()
            .WithCancellation(cancellationToken))
        {
            foreach (var chunk in page.Values.Chunk(VaultStorageLimits.MaxActionsPerTransaction))
            {
                removed += await DeleteChunkAsync(partition, chunk, cancellationToken);
            }
        }

        return removed;
    }

    private async Task<int> DeleteChunkAsync(string partition, IEnumerable<TableEntity> chunk, CancellationToken cancellationToken)
    {
        var actions = chunk
            .Select(row => new TableTransactionAction(TableTransactionActionType.Delete, new TableEntity(partition, row.RowKey), row.ETag))
            .ToList();
        try
        {
            await _table.SubmitTransactionAsync(actions, cancellationToken);
            return actions.Count;
        }
        catch (TableTransactionFailedException exception) when (exception.Status is NotFoundStatus or PreconditionFailedStatus)
        {
            return 0;
        }
    }

    private static TimeSpan SecondsToNextMinute(DateTimeOffset utc) =>
        Minute - TimeSpan.FromTicks(utc.Ticks % TimeSpan.TicksPerMinute);

    private static string RowKeyOf(Guid userId, DateTimeOffset utc) =>
        $"{userId.ToString(RowKeyGuidFormat, CultureInfo.InvariantCulture)}_{utc.ToString(RowKeyMinuteFormat, CultureInfo.InvariantCulture)}";
}
