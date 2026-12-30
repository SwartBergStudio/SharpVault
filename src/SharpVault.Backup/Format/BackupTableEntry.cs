// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Backup.Format;

public sealed class BackupTableEntry
{
    public string Name { get; set; } = string.Empty;

    public long Rows { get; set; }

    public List<BackupFileEntry> Files { get; set; } = [];
}
