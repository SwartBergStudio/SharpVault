// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Features.Users.Scheduling;

namespace SharpVault.Application.Features.Users.Common;

public static class UserAdminMessages
{
    public static readonly string ReasonTooShort = $"The reason must be at least {ReasonRules.MinLength} characters.";

    public static readonly string ReasonTooLong = $"The reason must be at most {ReasonRules.MaxLength} characters.";

    public const string ReasonNotAllowed = "The reason contains characters that are not allowed.";

    public const string CategoryInvalid = "Choose a reason category.";

    public const string CannotLockSelf = "You cannot lock your own account.";

    public const string AlreadyLocked = "This user is already locked.";

    public const string AlreadyActive = "This user is already active.";

    public const string ReceivedSharesNotRevoked = "The user is locked, but some received shares could not be revoked. Lock the user again to finish.";

    public static readonly string LockTimeOutOfRange =
        $"The lock time must be at least {LockScheduleLimits.MinDelay.TotalMinutes} minutes from now and at most {LockScheduleLimits.MaxDelay.TotalDays} days from now.";

    public const string LockAlreadyScheduled = "A lock is already scheduled for this user. Cancel it before scheduling another.";

    public const string LockTimePassed = "The scheduled lock time has passed, so it can no longer be cancelled. Unlock the user instead if needed.";

    public const string CannotCancelOwnScheduledLock = "You cannot cancel a lock scheduled on your own account.";

    public const string ScheduleIdInvalid = "Choose a scheduled lock to cancel.";
}
