// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Domain.Users;

public sealed class LockSchedule
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public DateTimeOffset LockAt { get; set; }

    public Guid ScheduledBy { get; set; }

    public DateTimeOffset ScheduledAt { get; set; }

    public ReasonCategory Category { get; set; }

    public string Reason { get; set; } = string.Empty;
}
