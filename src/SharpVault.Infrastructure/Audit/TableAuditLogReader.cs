// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure;
using Azure.Data.Tables;
using Mapster;
using SharpVault.Application.Common.Exceptions;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Domain.Audit;
using SharpVault.Infrastructure.Storage;

namespace SharpVault.Infrastructure.Audit;

public sealed class TableAuditLogReader(TableServiceClient tableServiceClient) : IAuditLogReader
{
    private const int BadRequestStatus = 400;
    private const string AndSeparator = " and ";
    private const string OrSeparator = " or ";

    private readonly TableClient _auditTable = tableServiceClient.GetTableClient(TableNames.AuditLog);
    private readonly TableClient _secretAuditTable = tableServiceClient.GetTableClient(TableNames.SecretAuditLog);

    public async Task<AuditSearchPage> SearchAsync(
        AuditSearchCriteria criteria,
        AuditCursor? cursor,
        int pageSize,
        int maxStorageCalls,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxStorageCalls, 1);

        var months = AuditKeys.MonthsNewestFirst(criteria.FromInclusive, criteria.ToExclusive);
        var monthIndex = StartingMonthIndex(months, cursor);
        var storageToken = cursor?.StorageToken;
        var entries = new List<AuditEntry>(pageSize);
        var storageCalls = 0;

        while (monthIndex < months.Count && entries.Count < pageSize && storageCalls < maxStorageCalls)
        {
            var page = await ReadFirstPageAsync(criteria, months[monthIndex], storageToken, pageSize - entries.Count, cancellationToken);
            storageCalls++;
            entries.AddRange(page.Values.Select(entity => entity.Adapt<AuditEntry>()));

            if (page.ContinuationToken is not null)
            {
                storageToken = page.ContinuationToken;
                continue;
            }

            monthIndex++;
            storageToken = null;
        }

        var next = monthIndex < months.Count ? new AuditCursor(months[monthIndex], storageToken) : null;
        return new AuditSearchPage(entries, next, storageCalls);
    }

    public async Task<SecretAuditPage> ListForSecretAsync(
        Guid ownerId,
        Guid secretId,
        int pageSize,
        string? afterRowKey,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        var lowerBound = afterRowKey ?? SecretAuditKeys.RangeStart(secretId);
        var filter = TableClient.CreateQueryFilter(
            $"PartitionKey eq {SecretAuditKeys.PartitionKey(ownerId)} and RowKey gt {lowerBound} and RowKey lt {SecretAuditKeys.RangeEnd(secretId)}");

        await foreach (var page in _secretAuditTable
            .QueryAsync<SecretAuditLogTableEntity>(filter, maxPerPage: pageSize, cancellationToken: cancellationToken)
            .AsPages(null, pageSize)
            .WithCancellation(cancellationToken))
        {
            var entries = page.Values.Select(entity => entity.Adapt<AuditEntry>()).ToList();
            var next = page.ContinuationToken is not null && page.Values.Count > 0 ? page.Values[^1].RowKey : null;
            return new SecretAuditPage(entries, next);
        }

        return new SecretAuditPage([], null);
    }

    private static int StartingMonthIndex(IReadOnlyList<string> months, AuditCursor? cursor)
    {
        if (cursor is null)
        {
            return 0;
        }

        var index = months.ToList().IndexOf(cursor.Month);
        return index < 0 ? throw new InvalidContinuationTokenException() : index;
    }

    private async Task<StoragePage<AuditLogTableEntity>> ReadFirstPageAsync(
        AuditSearchCriteria criteria,
        string month,
        string? storageToken,
        int maxPerPage,
        CancellationToken cancellationToken)
    {
        var filter = BuildSearchFilter(criteria, month);

        try
        {
            await foreach (var page in _auditTable
                .QueryAsync<AuditLogTableEntity>(filter, maxPerPage: maxPerPage, cancellationToken: cancellationToken)
                .AsPages(storageToken, maxPerPage)
                .WithCancellation(cancellationToken))
            {
                return new StoragePage<AuditLogTableEntity>(page.Values, page.ContinuationToken);
            }
        }
        catch (RequestFailedException exception) when (storageToken is not null && exception.Status == BadRequestStatus)
        {
            throw new InvalidContinuationTokenException(exception);
        }

        return new StoragePage<AuditLogTableEntity>([], null);
    }

    private static string BuildSearchFilter(AuditSearchCriteria criteria, string month)
    {
        var clauses = new List<string>
        {
            TableClient.CreateQueryFilter(
                $"PartitionKey eq {month} and RowKey ge {AuditKeys.RowKeyFloor(criteria.ToExclusive)} and RowKey lt {AuditKeys.RowKeyCeiling(criteria.FromInclusive)}"),
        };

        if (criteria.UserId is { } userId)
        {
            clauses.Add(UserClause(userId));
        }

        if (criteria.EventTypes.Count > 0)
        {
            clauses.Add(EventTypeClause(criteria.EventTypes));
        }

        return string.Join(AndSeparator, clauses);
    }

    private static string UserClause(Guid userId)
    {
        var id = userId.ToString("D");
        return TableClient.CreateQueryFilter(
            $"(ActorId eq {id} or TargetId eq {id} or OwnerId eq {id} or RecipientId eq {id})");
    }

    private static string EventTypeClause(IReadOnlyList<AuditEventType> eventTypes)
    {
        var terms = eventTypes.Select(eventType => TableClient.CreateQueryFilter($"EventType eq {eventType.ToString()}"));
        return "(" + string.Join(OrSeparator, terms) + ")";
    }

    private sealed record StoragePage<T>(IReadOnlyList<T> Values, string? ContinuationToken);
}
