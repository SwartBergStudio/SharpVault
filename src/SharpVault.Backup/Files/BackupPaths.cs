// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.RegularExpressions;
using SharpVault.Backup.Errors;
using SharpVault.Backup.Format;

namespace SharpVault.Backup.Files;

public static partial class BackupPaths
{
    private const UnixFileMode OwnerOnlyDirectory = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    [GeneratedRegex(@"^(?<table>[A-Za-z][A-Za-z0-9]{2,62})-[0-9]{5}\.svbk\z")]
    private static partial Regex DataFileNamePattern();

    public static string DataFileName(string tableName, int index)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        ArgumentOutOfRangeException.ThrowIfLessThan(index, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, BackupFormat.MaxFilesPerTable);

        return string.Create(CultureInfo.InvariantCulture, $"{tableName}-{index:D5}{BackupFormat.DataFileExtension}");
    }

    public static void RequireNewOrEmptyOutput(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        var fullDirectory = Path.GetFullPath(directory);
        if (File.Exists(fullDirectory))
        {
            throw new BackupRefusedException(BackupMessages.OutputNotEmpty);
        }

        if (!Directory.Exists(fullDirectory))
        {
            return;
        }

        RefuseReparsePoint(fullDirectory);
        if (Directory.EnumerateFileSystemEntries(fullDirectory).Any())
        {
            throw new BackupRefusedException(BackupMessages.OutputNotEmpty);
        }
    }

    public static string PrepareOutputDirectory(string directory)
    {
        RequireNewOrEmptyOutput(directory);

        var fullDirectory = Path.GetFullPath(directory);
        if (!Directory.Exists(fullDirectory))
        {
            Directory.CreateDirectory(fullDirectory);
        }

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(fullDirectory, OwnerOnlyDirectory);
        }

        return fullDirectory;
    }

    public static string RequireExistingFolder(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        var fullDirectory = Path.GetFullPath(directory);
        if (!Directory.Exists(fullDirectory))
        {
            throw new BackupRefusedException(BackupMessages.FolderMissing);
        }

        RefuseReparsePoint(fullDirectory);

        return fullDirectory;
    }

    public static string ResolveDataFile(string directory, string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(fileName);

        var match = DataFileNamePattern().Match(fileName);
        if (!match.Success || !TablePlan.IsIncluded(match.Groups["table"].Value))
        {
            throw new BackupRefusedException(BackupMessages.UnsafeFileName);
        }

        return ResolveContained(directory, fileName);
    }

    public static string ResolveFixedFile(string directory, string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(fileName);

        if (fileName is not (BackupFormat.ManifestFileName or BackupFormat.SignatureFileName))
        {
            throw new BackupRefusedException(BackupMessages.UnsafeFileName);
        }

        return ResolveContained(directory, fileName);
    }

    private static string ResolveContained(string directory, string fileName)
    {
        var fullDirectory = Path.GetFullPath(directory);
        var prefix = Path.EndsInDirectorySeparator(fullDirectory) ? fullDirectory : fullDirectory + Path.DirectorySeparatorChar;
        var joined = Path.Join(fullDirectory, fileName);
        var resolved = Path.GetFullPath(joined);
        if (!string.Equals(resolved, joined, PathComparison()) || !resolved.StartsWith(prefix, PathComparison()))
        {
            throw new BackupRefusedException(BackupMessages.UnsafePath);
        }

        RefuseReparsePoint(resolved);

        return resolved;
    }

    private static void RefuseReparsePoint(string path)
    {
        FileSystemInfo entry = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
        if (entry.LinkTarget is not null || (entry.Exists && entry.Attributes.HasFlag(FileAttributes.ReparsePoint)))
        {
            throw new BackupRefusedException(BackupMessages.ReparsePoint);
        }
    }

    private static StringComparison PathComparison() =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
}
