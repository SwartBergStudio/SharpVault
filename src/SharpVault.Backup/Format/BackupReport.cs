// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;

namespace SharpVault.Backup.Format;

public static class BackupReport
{
    public static void PrintTable(BackupTableEntry table)
    {
        ArgumentNullException.ThrowIfNull(table);

        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, BackupMessages.TableSummary, table.Name, table.Rows, table.Files.Count));
        foreach (var file in table.Files)
        {
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture, BackupMessages.FileSummary, file.Name, file.Rows, file.Bytes));
        }
    }

    public static string KeyIdsText(IReadOnlyList<string> keyIds)
    {
        ArgumentNullException.ThrowIfNull(keyIds);

        return keyIds.Count == 0 ? BackupMessages.NoKeyIds : string.Join(", ", keyIds);
    }
}
