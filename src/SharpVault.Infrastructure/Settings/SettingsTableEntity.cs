// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure;
using Azure.Data.Tables;

namespace SharpVault.Infrastructure.Settings;

internal sealed class SettingsTableEntity : ITableEntity
{
    public string PartitionKey { get; set; } = string.Empty;

    public string RowKey { get; set; } = string.Empty;

    public DateTimeOffset? Timestamp { get; set; }

    public ETag ETag { get; set; }

    public bool? AllowGuests { get; set; }

    public bool? OneTimeLinksEnabled { get; set; }

    public int? OneTimeLinkMaxLifetimeMinutes { get; set; }

    public int? TransferRequestLifetimeMinutes { get; set; }

    public int? IdleLockTimeoutSeconds { get; set; }

    public int? ClipboardClearSeconds { get; set; }

    public Guid? UpdatedBy { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }
}
