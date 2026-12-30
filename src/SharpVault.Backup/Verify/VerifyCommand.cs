// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Diagnostics;
using System.Globalization;
using SharpVault.Backup.Format;

namespace SharpVault.Backup.Verify;

public static class VerifyCommand
{
    public static void Run(string directory, byte[] masterKey, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        using var backup = BackupVerifier.Verify(directory, masterKey, cancellationToken);
        var manifest = backup.Manifest;

        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, BackupMessages.VerifyStarted, manifest.BackupId, manifest.StartedAt, manifest.CompletedAt));
        foreach (var table in manifest.Tables)
        {
            BackupReport.PrintTable(table);
        }

        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, BackupMessages.KeyIdsLine, BackupReport.KeyIdsText(manifest.KeyIds)));
        Console.WriteLine(string.Format(
            CultureInfo.InvariantCulture,
            BackupMessages.VerifyPassed,
            stopwatch.Elapsed.TotalSeconds,
            manifest.Tables.Count,
            manifest.Tables.Sum(table => table.Files.Count)));
    }
}
