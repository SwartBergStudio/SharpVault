// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Common.Models;
using SharpVault.Domain.Users;

namespace SharpVault.Application.Common.Interfaces;

public interface ILockScheduleStore
{
    Task<StoreWriteResult> AddAsync(LockSchedule schedule, CancellationToken cancellationToken);

    Task<IReadOnlyList<LockSchedule>> ListDueAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken);

    Task DeleteAsync(LockSchedule schedule, CancellationToken cancellationToken);
}
