// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Nodes;
using SharpVault.Backup.Crypto;
using SharpVault.Backup.Errors;
using SharpVault.Backup.Files;
using SharpVault.Backup.Format;

namespace SharpVault.Backup.Verify;

public static class BackupVerifier
{
    private const long MaxSealedFileOverhead = BackupCrypto.NonceSize + BackupCrypto.TagSize;

    public static VerifiedBackup Verify(string directory, byte[] masterKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(masterKey);

        var folder = BackupPaths.RequireExistingFolder(directory);
        var manifestBytes = BackupFileStore.ReadAtMost(BackupPaths.ResolveFixedFile(folder, BackupFormat.ManifestFileName), BackupFormat.MaxManifestBytes);
        var signature = BackupFileStore.ReadAtMost(BackupPaths.ResolveFixedFile(folder, BackupFormat.SignatureFileName), BackupFormat.SignatureLength);
        var root = BackupJson.ParseStrict(manifestBytes) as JsonObject ?? throw new BackupIntegrityException();

        var keys = BackupCrypto.DeriveKeys(masterKey, ReadBackupId(root));
        try
        {
            RequireValidSignature(keys, manifestBytes, signature);
            var manifest = ReadManifest(root);
            RequireSupportedManifest(manifest);
            RequireExpectedFileNames(folder, manifest);
            RequireExactContents(folder, manifest);

            var backup = new VerifiedBackup(folder, manifest, keys);
            RequireCompleteTables(backup, cancellationToken);
            return backup;
        }
        catch
        {
            keys.Dispose();
            throw;
        }
    }

    private static Guid ReadBackupId(JsonObject root) =>
        root[nameof(BackupManifest.BackupId)] is JsonValue value
        && value.TryGetValue(out string? text)
        && Guid.TryParse(text, out var backupId)
            ? backupId
            : throw new BackupIntegrityException();

    private static void RequireValidSignature(BackupKeySet keys, byte[] manifestBytes, byte[] signature)
    {
        if (!BackupCrypto.VerifyManifest(keys, manifestBytes, signature))
        {
            throw new BackupIntegrityException();
        }
    }

    private static BackupManifest ReadManifest(JsonObject root)
    {
        try
        {
            return root.Deserialize<BackupManifest>(BackupJson.Options) ?? throw new BackupIntegrityException();
        }
        catch (JsonException)
        {
            throw new BackupIntegrityException();
        }
    }

    private static void RequireSupportedManifest(BackupManifest manifest)
    {
        if (manifest.FormatVersion != BackupFormat.Version || manifest.KeyIds.Count > BackupFormat.MaxKeyIds)
        {
            throw new BackupIntegrityException();
        }

        if (manifest.Tables.Count != TablePlan.IncludedTables.Count)
        {
            throw new BackupIntegrityException();
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var table in manifest.Tables)
        {
            if (!TablePlan.IsIncluded(table.Name))
            {
                throw new BackupRefusedException(BackupMessages.UnknownTable);
            }

            if (!seen.Add(table.Name))
            {
                throw new BackupIntegrityException();
            }
        }
    }

    private static void RequireExpectedFileNames(string folder, BackupManifest manifest)
    {
        foreach (var table in manifest.Tables)
        {
            for (var index = 0; index < table.Files.Count; index++)
            {
                var file = table.Files[index];
                BackupPaths.ResolveDataFile(folder, file.Name);
                if (file.Name != BackupPaths.DataFileName(table.Name, index + 1))
                {
                    throw new BackupIntegrityException();
                }

                RequireFileLimits(file);
            }
        }
    }

    private static void RequireFileLimits(BackupFileEntry file)
    {
        var largestSealedFile = BackupFormat.MaxBytesPerFile + MaxSealedFileOverhead;
        if (file.Rows < 1 || file.Rows > BackupFormat.MaxRowsPerFile || file.Bytes <= MaxSealedFileOverhead || file.Bytes > largestSealedFile)
        {
            throw new BackupIntegrityException();
        }
    }

    private static void RequireExactContents(string folder, BackupManifest manifest)
    {
        var expected = new HashSet<string>(StringComparer.Ordinal) { BackupFormat.ManifestFileName, BackupFormat.SignatureFileName };
        foreach (var file in manifest.Tables.SelectMany(table => table.Files))
        {
            expected.Add(file.Name);
        }

        foreach (var entry in Directory.EnumerateFileSystemEntries(folder))
        {
            if (!expected.Remove(Path.GetFileName(entry)))
            {
                throw new BackupIntegrityException();
            }
        }

        if (expected.Count > 0)
        {
            throw new BackupIntegrityException();
        }
    }

    private static void RequireCompleteTables(VerifiedBackup backup, CancellationToken cancellationToken)
    {
        foreach (var table in backup.Manifest.Tables)
        {
            long rows = 0;
            foreach (var file in table.Files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                rows += backup.ReadRows(file).LongCount();
            }

            if (rows != table.Rows)
            {
                throw new BackupIntegrityException();
            }
        }
    }
}
