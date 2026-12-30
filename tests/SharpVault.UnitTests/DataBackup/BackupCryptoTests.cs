// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Cryptography;
using System.Text;
using SharpVault.Backup.Crypto;
using SharpVault.Backup.Errors;

namespace SharpVault.UnitTests.DataBackup;

[Trait("Category", "Security")]
[Collection(nameof(BackupUnitGroup))]
public sealed class BackupCryptoTests
{
    private const string FileName = "Users-00001.svbk";
    private const string OtherFileName = "Settings-00001.svbk";

    private static readonly byte[] Plaintext = Encoding.UTF8.GetBytes("{\"PartitionKey\":\"owner\",\"RowKey\":\"row\"}\n");

    [Fact]
    public void Crypto_EncryptDecrypt_RoundTripsAndBindsTheFileName()
    {
        var backupId = Guid.NewGuid();
        using var keys = BackupCrypto.DeriveKeys(RandomNumberGenerator.GetBytes(BackupCrypto.KeySize), backupId);
        var sealedFile = BackupCrypto.EncryptFile(keys, backupId, FileName, Plaintext);

        Assert.Equal(BackupCrypto.NonceSize + Plaintext.Length + BackupCrypto.TagSize, sealedFile.Length);
        Assert.Equal(Plaintext, BackupCrypto.DecryptFile(keys, backupId, FileName, sealedFile));
        Assert.Throws<BackupIntegrityException>(() => BackupCrypto.DecryptFile(keys, backupId, OtherFileName, sealedFile));
        Assert.Throws<BackupIntegrityException>(() => BackupCrypto.DecryptFile(keys, Guid.NewGuid(), FileName, sealedFile));
    }
}
