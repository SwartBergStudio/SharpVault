// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Cryptography;
using SharpVault.Backup.Errors;

namespace SharpVault.Backup.Crypto;

public static class BackupKeyText
{
    public const int KeyLength = 32;

    public static byte[] Decode(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        var key = new byte[KeyLength];
        if (Convert.TryFromBase64String(text, key, out var written) && written == KeyLength)
        {
            return key;
        }

        CryptographicOperations.ZeroMemory(key);
        throw new BackupRefusedException(BackupMessages.KeyInvalid);
    }

    public static bool IsValid(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        Span<byte> buffer = stackalloc byte[KeyLength + 1];
        try
        {
            return Convert.TryFromBase64String(text, buffer, out var written) && written == KeyLength;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
        }
    }
}
