// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Domain.Users;

namespace SharpVault.Application.Common.Models;

public sealed record CachedUserAccess(
    UserStatus Status,
    DateTimeOffset LastSignInAt,
    bool IsAdmin = false,
    DateTimeOffset? RoleObservedAt = null,
    DateTimeOffset? ScheduledLockAt = null);
