// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Application.Features.Users.Scheduling;

public sealed record ScheduledLockRunResult(bool Skipped, bool LeaseLost, int Applied, int Refused, int Removed, int Deferred, int Failed)
{
    public static ScheduledLockRunResult Idle { get; } = new(false, false, 0, 0, 0, 0, 0);

    public static ScheduledLockRunResult NotAcquired { get; } = new(true, false, 0, 0, 0, 0, 0);
}
