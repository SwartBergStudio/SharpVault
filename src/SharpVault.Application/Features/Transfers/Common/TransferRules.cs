// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.Users.Common;
using SharpVault.Application.Features.Vault.Common;
using SharpVault.Domain.Transfers;
using SharpVault.Domain.Users;

namespace SharpVault.Application.Features.Transfers.Common;

public static class TransferRules
{
    public static bool RequiresLockedSource(ReasonCategory category) =>
        category is ReasonCategory.LeftCompany or ReasonCategory.Dismissed or ReasonCategory.Deceased;

    public static bool IsActiveAdmin(Versioned<User>? user, DateTimeOffset now) =>
        user is { Value: { IsAdmin: true } admin } && !UserLockRules.IsLockedAt(admin.Status, admin.ScheduledLockAt, now);

    public static bool SourceLockSatisfied(User source) =>
        source.Status == UserStatus.Locked || source.ScheduledLockAt is not null;

    public static bool CanAbort(TransferState state) =>
        state is TransferState.Approved or TransferState.Staging or TransferState.Blocked;

    public static bool IsFinal(TransferState state) =>
        state is TransferState.Rejected or TransferState.Expired or TransferState.Aborted or TransferState.Completed;

    public static bool FolderLimitAllows(int targetActiveFolders, int inScopeActiveFolders) =>
        targetActiveFolders + inScopeActiveFolders + 1 <= VaultLimits.MaxFoldersPerVault;
}
