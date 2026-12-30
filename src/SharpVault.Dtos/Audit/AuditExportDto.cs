// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Dtos.Audit;

public sealed class AuditExportDto
{
    public string FileName { get; set; } = string.Empty;

    public string Csv { get; set; } = string.Empty;

    public int RowCount { get; set; }

    public bool IsTruncated { get; set; }

    public DateTimeOffset? CompleteFrom { get; set; }
}
