// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Cryptography;

namespace SharpVault.Backup.Crypto;

public sealed class BackupKeySet(byte[] fileKey, byte[] manifestKey) : IDisposable
{
    private bool _disposed;

    internal byte[] FileKey
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return fileKey;
        }
    }

    internal byte[] ManifestKey
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return manifestKey;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        CryptographicOperations.ZeroMemory(fileKey);
        CryptographicOperations.ZeroMemory(manifestKey);
        _disposed = true;
    }
}
