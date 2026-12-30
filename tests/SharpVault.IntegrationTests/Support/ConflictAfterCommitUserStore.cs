// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Domain.Users;

namespace SharpVault.IntegrationTests.Support;

public sealed class ConflictAfterCommitUserStore(IUserStore inner, Guid targetUserId, UserStatus status, bool commitFirst) : IUserStore
{
    private int _fired;

    public Task<Versioned<User>?> GetAsync(Guid userId, CancellationToken cancellationToken) =>
        inner.GetAsync(userId, cancellationToken);

    public Task<StoreWriteResult> AddAsync(User user, CancellationToken cancellationToken) =>
        inner.AddAsync(user, cancellationToken);

    public async Task<StoreWriteResult> ReplaceAsync(User user, string etag, CancellationToken cancellationToken)
    {
        var targetsLockWrite = user.Id == targetUserId && user.Status == status;
        if (!targetsLockWrite || Interlocked.Exchange(ref _fired, 1) != 0)
        {
            return await inner.ReplaceAsync(user, etag, cancellationToken);
        }

        if (commitFirst)
        {
            await inner.ReplaceAsync(user, etag, cancellationToken);
        }

        return StoreWriteResult.Conflict;
    }

    public Task<UserListPage> ListAsync(int pageSize, Guid? afterUserId, CancellationToken cancellationToken) =>
        inner.ListAsync(pageSize, afterUserId, cancellationToken);

    public Task<IReadOnlyList<User>> ListAdminsAsync(int limit, CancellationToken cancellationToken) =>
        inner.ListAdminsAsync(limit, cancellationToken);

    public Task<IReadOnlyDictionary<Guid, string>> GetDisplayNamesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken) =>
        inner.GetDisplayNamesAsync(userIds, cancellationToken);

    public Task<IReadOnlyDictionary<Guid, string>> ListDisplayNamesAsync(int maxPages, CancellationToken cancellationToken) =>
        inner.ListDisplayNamesAsync(maxPages, cancellationToken);
}
