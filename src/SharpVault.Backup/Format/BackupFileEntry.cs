// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Backup.Format;

public sealed class BackupFileEntry
{
    public string Name { get; set; } = string.Empty;

    public long Rows { get; set; }

    public long Bytes { get; set; }

    public string Sha256 { get; set; } = string.Empty;
}
