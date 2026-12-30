// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Backup.Errors;

namespace SharpVault.Backup.Files;

public static class BackupFileStore
{
    private const UnixFileMode OwnerOnlyFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    public static void WriteNew(string path, ReadOnlySpan<byte> bytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = OwnerOnlyFile;
        }

        using var stream = new FileStream(path, options);
        stream.Write(bytes);
    }

    public static byte[] ReadAtMost(string path, int maxBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var info = new FileInfo(path);
        if (!info.Exists || info.Length > maxBytes)
        {
            throw new BackupIntegrityException();
        }

        return File.ReadAllBytes(path);
    }

    public static byte[] ReadExpected(string path, long expectedLength)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (expectedLength < 0 || expectedLength > int.MaxValue)
        {
            throw new BackupIntegrityException();
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length != expectedLength)
        {
            throw new BackupIntegrityException();
        }

        var bytes = new byte[expectedLength];
        try
        {
            stream.ReadExactly(bytes);
        }
        catch (EndOfStreamException)
        {
            throw new BackupIntegrityException();
        }

        if (stream.ReadByte() != -1)
        {
            throw new BackupIntegrityException();
        }

        return bytes;
    }
}
