// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using Azure;
using Azure.Data.Tables;
using SharpVault.Backup.Errors;
using SharpVault.Backup.Format;
using SharpVault.Backup.Verify;
using SharpVault.Infrastructure.Storage;

namespace SharpVault.Backup.Restore;

internal static class RestoreTables
{
    public static async Task RequireEmptyAsync(TableServiceClient tableService, CancellationToken cancellationToken)
    {
        foreach (var name in TableNames.All)
        {
            if (!await IsEmptyAsync(tableService.GetTableClient(name), cancellationToken))
            {
                throw new BackupRefusedException(string.Format(CultureInfo.InvariantCulture, BackupMessages.TargetNotEmpty, name));
            }
        }
    }

    public static IEnumerable<BackupFileEntry> FilesOf(VerifiedBackup backup, string tableName)
    {
        ArgumentNullException.ThrowIfNull(backup);

        return backup.Manifest.Tables.Single(table => table.Name == tableName).Files;
    }

    private static async Task<bool> IsEmptyAsync(TableClient table, CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var page in table.QueryAsync<TableEntity>(select: ["PartitionKey"], maxPerPage: 1, cancellationToken: cancellationToken).AsPages())
            {
                if (page.Values.Count > 0)
                {
                    return false;
                }
            }

            return true;
        }
        catch (RequestFailedException exception) when (exception.Status == (int)HttpStatusCode.NotFound)
        {
            return true;
        }
    }
}
