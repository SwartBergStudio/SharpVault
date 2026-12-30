// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Domain.Users;

namespace SharpVault.Application.Features.Users.Common;

public static class UserLockRules
{
    public static bool IsLockedAt(UserStatus status, DateTimeOffset? scheduledLockAt, DateTimeOffset now) =>
        status != UserStatus.Active || (scheduledLockAt is { } lockAt && lockAt <= now);
}
