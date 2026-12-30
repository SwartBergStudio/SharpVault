// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Application.Features.Users.Scheduling;

public sealed class ScheduledLockOptions
{
    public const string SectionName = "ScheduledLocks";

    public bool Enabled { get; set; } = true;

    public TimeSpan InitialDelay { get; set; } = TimeSpan.FromSeconds(30);

    public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(1);

    public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromMinutes(2);
}
