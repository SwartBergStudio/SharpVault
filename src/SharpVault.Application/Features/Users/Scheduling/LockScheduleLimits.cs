// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Application.Features.Users.Scheduling;

public static class LockScheduleLimits
{
    public static readonly TimeSpan MinDelay = TimeSpan.FromMinutes(5);

    public static readonly TimeSpan MaxDelay = TimeSpan.FromDays(365);

    public const int MaxDuePerRun = 100;
}
