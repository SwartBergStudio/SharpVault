// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Backup.Format;

public static class BackupFormat
{
    public const int Version = 1;

    public const int MaxRowsPerFile = 50_000;

    public const int MaxBytesPerFile = 32 * 1024 * 1024;

    public const int MaxKeyIds = 1_000;

    public const int MaxFilesPerTable = 99_999;

    public const int MaxManifestBytes = 16 * 1024 * 1024;

    public const int SignatureLength = 64;

    public const string ManifestFileName = "manifest.json";

    public const string SignatureFileName = "manifest.hmac";

    public const string DataFileExtension = ".svbk";
}
