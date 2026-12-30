// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using SharpVault.Backup.Errors;

namespace SharpVault.Backup.Crypto;

public static class BackupCrypto
{
    public const int NonceSize = 12;
    public const int TagSize = 16;
    public const int KeySize = 32;

    private const string FileKeyInfo = "sharpvault-backup-file-v1";
    private const string ManifestKeyInfo = "sharpvault-backup-manifest-v1";
    private const string AssociatedDataSeparator = "/";

    public static BackupKeySet DeriveKeys(byte[] masterKey, Guid backupId)
    {
        ArgumentNullException.ThrowIfNull(masterKey);
        ArgumentOutOfRangeException.ThrowIfNotEqual(masterKey.Length, KeySize);

        var salt = backupId.ToByteArray();
        var fileKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, masterKey, KeySize, salt, Encoding.UTF8.GetBytes(FileKeyInfo));
        var manifestKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, masterKey, KeySize, salt, Encoding.UTF8.GetBytes(ManifestKeyInfo));

        return new BackupKeySet(fileKey, manifestKey);
    }

    public static byte[] EncryptFile(BackupKeySet keys, Guid backupId, string fileName, ReadOnlySpan<byte> plaintext)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        var sealedFile = new byte[NonceSize + plaintext.Length + TagSize];
        var nonce = sealedFile.AsSpan(0, NonceSize);
        var ciphertext = sealedFile.AsSpan(NonceSize, plaintext.Length);
        var tag = sealedFile.AsSpan(NonceSize + plaintext.Length, TagSize);

        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(keys.FileKey, TagSize);
        aes.Encrypt(nonce, plaintext, ciphertext, tag, AssociatedData(backupId, fileName));

        return sealedFile;
    }

    public static byte[] DecryptFile(BackupKeySet keys, Guid backupId, string fileName, ReadOnlySpan<byte> sealedFile)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        if (sealedFile.Length < NonceSize + TagSize)
        {
            throw new BackupIntegrityException();
        }

        var nonce = sealedFile[..NonceSize];
        var ciphertext = sealedFile.Slice(NonceSize, sealedFile.Length - NonceSize - TagSize);
        var tag = sealedFile[^TagSize..];
        var plaintext = new byte[ciphertext.Length];

        try
        {
            using var aes = new AesGcm(keys.FileKey, TagSize);
            aes.Decrypt(nonce, ciphertext, tag, plaintext, AssociatedData(backupId, fileName));
            return plaintext;
        }
        catch (CryptographicException)
        {
            CryptographicOperations.ZeroMemory(plaintext);
            throw new BackupIntegrityException();
        }
    }

    public static string SignManifest(BackupKeySet keys, ReadOnlySpan<byte> manifestBytes)
    {
        ArgumentNullException.ThrowIfNull(keys);

        Span<byte> mac = stackalloc byte[HMACSHA256.HashSizeInBytes];
        HMACSHA256.HashData(keys.ManifestKey, manifestBytes, mac);

        return Convert.ToHexStringLower(mac);
    }

    public static bool VerifyManifest(BackupKeySet keys, ReadOnlySpan<byte> manifestBytes, ReadOnlySpan<byte> signatureText)
    {
        ArgumentNullException.ThrowIfNull(keys);

        var expected = Encoding.ASCII.GetBytes(SignManifest(keys, manifestBytes));

        return CryptographicOperations.FixedTimeEquals(expected, signatureText);
    }

    private static byte[] AssociatedData(Guid backupId, string fileName) =>
        Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{backupId:N}{AssociatedDataSeparator}{fileName}"));
}
