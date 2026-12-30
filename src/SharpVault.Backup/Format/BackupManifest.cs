// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Backup.Format;

public sealed class BackupManifest
{
    public int FormatVersion { get; set; }

    public Guid BackupId { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset CompletedAt { get; set; }

    public string SourceHost { get; set; } = string.Empty;

    public List<string> ExcludedTables { get; set; } = [];

    public List<string> KeyIds { get; set; } = [];

    public List<BackupTableEntry> Tables { get; set; } = [];
}
