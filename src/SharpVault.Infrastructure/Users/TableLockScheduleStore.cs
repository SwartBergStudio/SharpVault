// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure;
using Azure.Data.Tables;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Domain.Users;
using SharpVault.Infrastructure.Storage;

namespace SharpVault.Infrastructure.Users;

public sealed class TableLockScheduleStore(TableServiceClient tableServiceClient) : ILockScheduleStore
{
    private const int ConflictStatus = 409;
    private const int MaxPageSize = 1000;
    private const string CategoryFormat = "G";

    private readonly TableClient _table = tableServiceClient.GetTableClient(TableNames.LockSchedules);

    public async Task<StoreWriteResult> AddAsync(LockSchedule schedule, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        try
        {
            await _table.AddEntityAsync(ToEntity(schedule), cancellationToken);
            return StoreWriteResult.Written;
        }
        catch (RequestFailedException exception) when (exception.Status == ConflictStatus)
        {
            return StoreWriteResult.AlreadyExists;
        }
    }

    public async Task<IReadOnlyList<LockSchedule>> ListDueAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, MaxPageSize);

        var filter = TableClient.CreateQueryFilter(
            $"PartitionKey eq {LockScheduleKeys.PartitionKey} and RowKey lt {LockScheduleKeys.DueUpperBound(now)}");

        await foreach (var page in _table
            .QueryAsync<LockScheduleTableEntity>(filter, maxPerPage: limit, cancellationToken: cancellationToken)
            .AsPages()
            .WithCancellation(cancellationToken))
        {
            if (page.Values.Count == 0 && page.ContinuationToken is not null)
            {
                continue;
            }

            return page.Values.Take(limit).Select(ToDomain).ToList();
        }

        return [];
    }

    public async Task DeleteAsync(LockSchedule schedule, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        var partitionKey = LockScheduleKeys.PartitionKey;
        var rowKey = LockScheduleKeys.RowKey(schedule.LockAt, schedule.UserId, schedule.Id);

        var existing = await _table.GetEntityIfExistsAsync<LockScheduleTableEntity>(
            partitionKey,
            rowKey,
            cancellationToken: cancellationToken);

        if (!existing.HasValue || existing.Value is null)
        {
            return;
        }

        await _table.DeleteEntityAsync(partitionKey, rowKey, existing.Value.ETag, cancellationToken);
    }

    private static LockScheduleTableEntity ToEntity(LockSchedule schedule) => new()
    {
        PartitionKey = LockScheduleKeys.PartitionKey,
        RowKey = LockScheduleKeys.RowKey(schedule.LockAt, schedule.UserId, schedule.Id),
        UserId = schedule.UserId,
        ScheduleId = schedule.Id,
        LockAt = schedule.LockAt.ToUniversalTime(),
        ScheduledBy = schedule.ScheduledBy,
        ScheduledAt = schedule.ScheduledAt.ToUniversalTime(),
        Category = schedule.Category.ToString(CategoryFormat),
        Reason = schedule.Reason,
    };

    private static LockSchedule ToDomain(LockScheduleTableEntity entity) => new()
    {
        Id = entity.ScheduleId,
        UserId = entity.UserId,
        LockAt = entity.LockAt,
        ScheduledBy = entity.ScheduledBy,
        ScheduledAt = entity.ScheduledAt,
        Category = Enum.Parse<ReasonCategory>(entity.Category),
        Reason = entity.Reason,
    };
}
