// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure;
using Azure.Data.Tables;
using SharpVault.Infrastructure.Storage;

namespace SharpVault.Infrastructure.Users;

internal sealed class UserTableEntity : ITableEntity, IWriteStamped
{
    public string PartitionKey { get; set; } = string.Empty;

    public string RowKey { get; set; } = string.Empty;

    public DateTimeOffset? Timestamp { get; set; }

    public ETag ETag { get; set; }

    public string DisplayName { get; set; } = string.Empty;

    public string? Email { get; set; }

    public string Status { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset LastSignInAt { get; set; }

    public bool IsAdmin { get; set; }

    public DateTimeOffset? RoleObservedAt { get; set; }

    public Guid? ScheduledLockId { get; set; }

    public DateTimeOffset? ScheduledLockAt { get; set; }

    public string? WriteId { get; set; }
}
