// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Application.Features.Users.Scheduling;

public interface IScheduledLockRunner
{
    Task<ScheduledLockRunResult> RunOnceAsync(CancellationToken cancellationToken);
}
