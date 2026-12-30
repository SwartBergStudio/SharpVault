// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Azure.Data.Tables;
using SharpVault.Backup.Crypto;
using SharpVault.Backup.Errors;
using SharpVault.Backup.Files;
using SharpVault.Backup.Format;

namespace SharpVault.Backup.Verify;

public sealed class VerifiedBackup(string folder, BackupManifest manifest, BackupKeySet keys) : IDisposable
{
    private const char RowSeparator = '\n';

    public string Folder { get; } = folder;

    public BackupManifest Manifest { get; } = manifest;

    public IEnumerable<TableEntity> ReadRows(BackupFileEntry file)
    {
        ArgumentNullException.ThrowIfNull(file);

        var plaintext = DecryptFile(file);
        try
        {
            long count = 0;
            var start = 0;
            while (start < plaintext.Length)
            {
                var end = Array.IndexOf(plaintext, (byte)RowSeparator, start);
                if (end <= start)
                {
                    throw new BackupIntegrityException();
                }

                var row = RowCodec.Decode(BackupJson.ParseStrict(plaintext.AsSpan(start, end - start)) as JsonObject ?? throw new BackupIntegrityException());
                count++;
                start = end + 1;
                yield return row;
            }

            if (count != file.Rows)
            {
                throw new BackupIntegrityException();
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public void Dispose() => keys.Dispose();

    private byte[] DecryptFile(BackupFileEntry file)
    {
        var path = BackupPaths.ResolveDataFile(Folder, file.Name);
        var sealedFile = BackupFileStore.ReadExpected(path, file.Bytes);
        if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(sealedFile)), file.Sha256, StringComparison.Ordinal))
        {
            throw new BackupIntegrityException();
        }

        return BackupCrypto.DecryptFile(keys, Manifest.BackupId, file.Name, sealedFile);
    }
}
