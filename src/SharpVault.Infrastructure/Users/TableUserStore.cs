// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using Azure;
using Azure.Data.Tables;
using Mapster;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.Audit.Common;
using SharpVault.Domain.Users;
using SharpVault.Infrastructure.Storage;

namespace SharpVault.Infrastructure.Users;

public sealed class TableUserStore(TableServiceClient tableServiceClient) : IUserStore
{
    private const int ConflictStatus = 409;
    private const int PreconditionFailedStatus = 412;
    private const int NotFoundStatus = 404;
    private const int MaxAdminLimit = 100;
    private const string UserIdFormat = "D";
    private static readonly string[] NameColumns = ["RowKey", "DisplayName"];

    private readonly TableClient _table = tableServiceClient.GetTableClient(TableNames.Users);

    public async Task<Versioned<User>?> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var response = await _table.GetEntityIfExistsAsync<UserTableEntity>(
            UserKeys.PartitionKey,
            UserKeys.RowKey(userId),
            cancellationToken: cancellationToken);

        if (!response.HasValue || response.Value is null)
        {
            return null;
        }

        return new Versioned<User>(response.Value.Adapt<User>(), response.Value.ETag.ToString());
    }

    public async Task<StoreWriteResult> AddAsync(User user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);

        try
        {
            await _table.AddRecoverableAsync(user.Adapt<UserTableEntity>(), cancellationToken);
            return StoreWriteResult.Written;
        }
        catch (RequestFailedException exception) when (exception.Status == ConflictStatus)
        {
            return StoreWriteResult.AlreadyExists;
        }
    }

    public async Task<StoreWriteResult> ReplaceAsync(User user, string etag, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentException.ThrowIfNullOrWhiteSpace(etag);

        try
        {
            await _table.ReplaceRecoverableAsync(user.Adapt<UserTableEntity>(), new ETag(etag), cancellationToken);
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

    public async Task<IReadOnlyList<User>> ListAdminsAsync(int limit, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, MaxAdminLimit);

        var filter = TableClient.CreateQueryFilter($"PartitionKey eq {UserKeys.PartitionKey} and IsAdmin eq {true}");

        await foreach (var page in _table
            .QueryAsync<UserTableEntity>(filter, maxPerPage: limit, cancellationToken: cancellationToken)
            .AsPages()
            .WithCancellation(cancellationToken))
        {
            if (page.Values.Count == 0 && page.ContinuationToken is not null)
            {
                continue;
            }

            return page.Values.Take(limit).Select(entity => entity.Adapt<User>()).ToList();
        }

        return [];
    }

    public async Task<UserListPage> ListAsync(int pageSize, Guid? afterUserId, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        var filter = afterUserId is { } after
            ? TableClient.CreateQueryFilter($"PartitionKey eq {UserKeys.PartitionKey} and RowKey gt {UserKeys.RowKey(after)}")
            : TableClient.CreateQueryFilter($"PartitionKey eq {UserKeys.PartitionKey}");

        await foreach (var page in _table
            .QueryAsync<UserTableEntity>(filter, maxPerPage: pageSize, cancellationToken: cancellationToken)
            .AsPages()
            .WithCancellation(cancellationToken))
        {
            if (page.Values.Count == 0 && page.ContinuationToken is not null)
            {
                continue;
            }

            var users = page.Values.Select(entity => entity.Adapt<User>()).ToList();
            return new UserListPage(users, NextAfter(page.ContinuationToken, users));
        }

        return new UserListPage([], null);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> GetDisplayNamesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(userIds.Count, AuditLimits.MaxNameLookupIds);

        var names = new ConcurrentDictionary<Guid, string>();
        var chunks = userIds.Distinct().Chunk(AuditLimits.NameChunkSize);

        await Parallel.ForEachAsync(
            chunks,
            new ParallelOptions { MaxDegreeOfParallelism = AuditLimits.NameLookupParallelism, CancellationToken = cancellationToken },
            async (chunk, token) =>
            {
                await AddDisplayNamesAsync(chunk, names, token);
            });

        return names;
    }

    public async Task<IReadOnlyDictionary<Guid, string>> ListDisplayNamesAsync(int maxPages, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPages, 1);

        var names = new Dictionary<Guid, string>();
        var filter = TableClient.CreateQueryFilter($"PartitionKey eq {UserKeys.PartitionKey}");
        var pagesRead = 0;

        await foreach (var page in _table
            .QueryAsync<UserTableEntity>(filter, maxPerPage: AuditLimits.DirectoryNamePageSize, select: NameColumns, cancellationToken: cancellationToken)
            .AsPages()
            .WithCancellation(cancellationToken))
        {
            foreach (var entity in page.Values)
            {
                names[Guid.ParseExact(entity.RowKey, UserIdFormat)] = entity.DisplayName;
            }

            pagesRead++;
            if (page.ContinuationToken is null || pagesRead >= maxPages)
            {
                break;
            }
        }

        return names;
    }

    private async Task AddDisplayNamesAsync(
        IEnumerable<Guid> chunk,
        ConcurrentDictionary<Guid, string> names,
        CancellationToken cancellationToken)
    {
        var rowTerms = chunk.Select(userId => TableClient.CreateQueryFilter($"RowKey eq {UserKeys.RowKey(userId)}"));
        var filter = TableClient.CreateQueryFilter($"PartitionKey eq {UserKeys.PartitionKey}")
            + " and ("
            + string.Join(" or ", rowTerms)
            + ")";

        await foreach (var entity in _table.QueryAsync<UserTableEntity>(filter, select: NameColumns, cancellationToken: cancellationToken))
        {
            names[Guid.ParseExact(entity.RowKey, UserIdFormat)] = entity.DisplayName;
        }
    }

    private static Guid? NextAfter(string? continuationToken, List<User> users) =>
        continuationToken is null || users.Count == 0 ? null : users[^1].Id;
}
