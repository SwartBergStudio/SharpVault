// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Backup.Errors;
using SharpVault.Infrastructure.Storage;

namespace SharpVault.Backup.Format;

public static class TablePlan
{
    private static readonly (string Name, TableDisposition Disposition)[] Plan =
    [
        (TableNames.Users, TableDisposition.Include),
        (TableNames.Settings, TableDisposition.Include),
        (TableNames.LockSchedules, TableDisposition.Include),
        (TableNames.Vaults, TableDisposition.Include),
        (TableNames.ShareInbox, TableDisposition.Include),
        (TableNames.TransferJobs, TableDisposition.Include),
        (TableNames.SessionRevocations, TableDisposition.Include),
        (TableNames.AuditLog, TableDisposition.Include),
        (TableNames.SecretAuditLog, TableDisposition.Include),
        (TableNames.OneTimeLinks, TableDisposition.Exclude),
        (TableNames.DataProtectionKeys, TableDisposition.Exclude),
        (TableNames.Maintenance, TableDisposition.Exclude),
        (TableNames.RevealCounters, TableDisposition.Exclude),
    ];

    private static readonly Dictionary<string, TableDisposition> Dispositions =
        Plan.ToDictionary(entry => entry.Name, entry => entry.Disposition, StringComparer.Ordinal);

    public static IReadOnlyList<string> IncludedTables { get; } =
        [.. Plan.Where(entry => entry.Disposition == TableDisposition.Include).Select(entry => entry.Name)];

    public static IReadOnlyList<string> ExcludedTables { get; } =
        [.. Plan.Where(entry => entry.Disposition == TableDisposition.Exclude).Select(entry => entry.Name)];

    public static bool IsIncluded(string tableName)
    {
        ArgumentNullException.ThrowIfNull(tableName);

        return Dispositions.TryGetValue(tableName, out var disposition) && disposition == TableDisposition.Include;
    }

    public static void EnsureEveryTableIsPlanned()
    {
        if (TableNames.All.Any(name => !Dispositions.ContainsKey(name)))
        {
            throw new BackupFailedException(BackupMessages.UnplannedTable);
        }
    }
}
