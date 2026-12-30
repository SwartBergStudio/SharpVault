// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Backup.Options;

public sealed class BackupKeyOptions
{
    public const string SectionName = "Backup";

    public string? Key { get; set; }
}
