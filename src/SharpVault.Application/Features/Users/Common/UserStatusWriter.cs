// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Mapster;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.Vault.Common;
using SharpVault.Domain.Users;
using SharpVault.Dtos.Users;

namespace SharpVault.Application.Features.Users.Common;

public sealed class UserStatusWriter(IUserStore users, IUserAccessCache cache, TimeProvider timeProvider)
{
    private const int MaxAttempts = 3;

    public async Task<Result<UserSummaryDto>> SetStatusAsync(
        Guid userId,
        UserStatus target,
        string alreadyInStatusMessage,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var committed = new CancellationTokenSource(VaultLimits.CommittedAuditTimeout, timeProvider);
        for (var attempt = 0; ; attempt++)
        {
            var stored = await users.GetAsync(userId, committed.Token);
            if (stored is null)
            {
                return Result<UserSummaryDto>.NotFound();
            }

            if (stored.Value.Status == target)
            {
                cache.Invalidate(userId);
                return Result<UserSummaryDto>.Rejected(alreadyInStatusMessage);
            }

            if (attempt == MaxAttempts)
            {
                return Result<UserSummaryDto>.Conflict();
            }

            var changed = stored.Value;
            changed.Status = target;
            changed.ScheduledLockId = null;
            changed.ScheduledLockAt = null;
            var write = await users.ReplaceAsync(changed, stored.ETag, committed.Token);
            if (write == StoreWriteResult.Written)
            {
                cache.Invalidate(userId);
                return Result<UserSummaryDto>.Success(changed.Adapt<UserSummaryDto>());
            }

            if (write == StoreWriteResult.NotFound)
            {
                return Result<UserSummaryDto>.NotFound();
            }
        }
    }
}
