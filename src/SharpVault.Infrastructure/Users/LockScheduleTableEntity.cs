// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure;
using Azure.Data.Tables;

namespace SharpVault.Infrastructure.Users;

internal sealed class LockScheduleTableEntity : ITableEntity
{
    public string PartitionKey { get; set; } = string.Empty;

    public string RowKey { get; set; } = string.Empty;

    public DateTimeOffset? Timestamp { get; set; }

    public ETag ETag { get; set; }

    public Guid UserId { get; set; }

    public Guid ScheduleId { get; set; }

    public DateTimeOffset LockAt { get; set; }

    public Guid ScheduledBy { get; set; }

    public DateTimeOffset ScheduledAt { get; set; }

    public string Category { get; set; } = string.Empty;

    public string Reason { get; set; } = string.Empty;
}
