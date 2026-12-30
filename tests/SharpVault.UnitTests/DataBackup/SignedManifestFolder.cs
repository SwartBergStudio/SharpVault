// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Text;
using System.Text.Json;
using SharpVault.Backup.Crypto;
using SharpVault.Backup.Format;
using SharpVault.Infrastructure.Storage;

namespace SharpVault.UnitTests.DataBackup;

public static class SignedManifestFolder
{
    public static BackupManifest ManifestWithTables(Guid backupId, Action<BackupTableEntry>? customise = null)
    {
        var tables = TablePlan.IncludedTables
            .Select(name => new BackupTableEntry { Name = name })
            .ToList();
        if (customise is not null && tables.Count > 0)
        {
            customise(tables[0]);
        }

        return new BackupManifest
        {
            FormatVersion = BackupFormat.Version,
            BackupId = backupId,
            StartedAt = DateTimeOffset.UnixEpoch,
            CompletedAt = DateTimeOffset.UnixEpoch.AddMinutes(1),
            SourceHost = "localhost",
            ExcludedTables = [.. TablePlan.ExcludedTables],
            KeyIds = [],
            Tables = tables,
        };
    }

    public static void Write(string folder, BackupManifest manifest, byte[] masterKey)
    {
        using var keys = BackupCrypto.DeriveKeys(masterKey, manifest.BackupId);
        var manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest, BackupJson.Options);
        File.WriteAllBytes(Path.Combine(folder, BackupFormat.ManifestFileName), manifestBytes);
        File.WriteAllBytes(Path.Combine(folder, BackupFormat.SignatureFileName), Encoding.ASCII.GetBytes(BackupCrypto.SignManifest(keys, manifestBytes)));
    }
}
