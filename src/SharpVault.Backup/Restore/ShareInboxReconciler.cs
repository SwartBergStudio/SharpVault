// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using Azure.Data.Tables;
using SharpVault.Backup.Errors;
using SharpVault.Backup.Verify;
using SharpVault.Domain.Sharing;
using SharpVault.Infrastructure.Sharing;
using SharpVault.Infrastructure.Storage;
using SharpVault.Infrastructure.Vaults;

namespace SharpVault.Backup.Restore;

internal static class ShareInboxReconciler
{
    private const string GuidFormat = "D";

    public static async Task<Outcome> WriteAsync(VerifiedBackup backup, TableClient inbox, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(backup);

        var grants = IndexGrants(backup, cancellationToken);
        var seen = new HashSet<(string PartitionKey, string RowKey)>();
        var kept = new TransactionPacker(inbox);
        long dropped = 0;
        foreach (var file in RestoreTables.FilesOf(backup, TableNames.ShareInbox))
        {
            foreach (var row in backup.ReadRows(file))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var key = (row.PartitionKey, row.RowKey);
                if (!grants.ContainsKey(key))
                {
                    dropped++;
                    continue;
                }

                seen.Add(key);
                await kept.AddAsync(row, cancellationToken);
            }
        }

        await kept.FlushAsync(cancellationToken);
        var added = await WriteMissingRowsAsync(grants, seen, inbox, cancellationToken);

        return new Outcome(kept.RowsWritten, dropped, added);
    }

    private static async Task<long> WriteMissingRowsAsync(
        Dictionary<(string PartitionKey, string RowKey), InboxSeed> grants,
        HashSet<(string PartitionKey, string RowKey)> seen,
        TableClient inbox,
        CancellationToken cancellationToken)
    {
        var missing = new TransactionPacker(inbox);
        var missingSeeds = grants.Values
            .Where(seed => !seen.Contains((seed.PartitionKey, seed.RowKey)))
            .OrderBy(seed => seed.PartitionKey, StringComparer.Ordinal);

        foreach (var seed in missingSeeds)
        {
            await missing.AddAsync(ToInboxRow(seed), cancellationToken);
        }

        await missing.FlushAsync(cancellationToken);

        return missing.RowsWritten;
    }

    private static Dictionary<(string PartitionKey, string RowKey), InboxSeed> IndexGrants(VerifiedBackup backup, CancellationToken cancellationToken)
    {
        var grants = new Dictionary<(string PartitionKey, string RowKey), InboxSeed>();
        foreach (var file in RestoreTables.FilesOf(backup, TableNames.Vaults))
        {
            foreach (var row in backup.ReadRows(file))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!row.RowKey.StartsWith(VaultKeys.GrantByRecipientPrefix, StringComparison.Ordinal))
                {
                    continue;
                }

                var seed = GrantSeed(row);
                if (!grants.TryAdd((seed.PartitionKey, seed.RowKey), seed))
                {
                    throw new BackupIntegrityException();
                }
            }
        }

        return grants;
    }

    private static InboxSeed GrantSeed(TableEntity grant)
    {
        var owner = ParseGuid(grant.PartitionKey);
        var recipient = ParseGuid(ReadString(grant, nameof(ShareGrantTableEntity.RecipientId)));
        var item = ParseGuid(ReadString(grant, nameof(ShareGrantTableEntity.ItemId)));
        var kind = ParseKind(ReadString(grant, nameof(ShareGrantTableEntity.ItemKind)));

        return new InboxSeed(
            ShareInboxKeys.PartitionKey(recipient),
            ShareInboxKeys.RowKey(owner, kind, item),
            owner.ToString(GuidFormat, CultureInfo.InvariantCulture),
            kind.ToString(),
            item.ToString(GuidFormat, CultureInfo.InvariantCulture),
            ReadDateTimeOffset(grant, nameof(ShareGrantTableEntity.GrantedAt)));
    }

    private static TableEntity ToInboxRow(InboxSeed seed) => new(seed.PartitionKey, seed.RowKey)
    {
        [nameof(ShareInboxTableEntity.OwnerId)] = seed.OwnerId,
        [nameof(ShareInboxTableEntity.ItemKind)] = seed.ItemKind,
        [nameof(ShareInboxTableEntity.ItemId)] = seed.ItemId,
        [nameof(ShareInboxTableEntity.SharedAt)] = seed.SharedAt,
    };

    private static string ReadString(TableEntity row, string column) =>
        row.TryGetValue(column, out var value) && value is string text ? text : throw new BackupIntegrityException();

    private static DateTimeOffset ReadDateTimeOffset(TableEntity row, string column) =>
        row.TryGetValue(column, out var value) && value is DateTimeOffset moment ? moment : throw new BackupIntegrityException();

    private static Guid ParseGuid(string text) =>
        Guid.TryParseExact(text, GuidFormat, out var id) ? id : throw new BackupIntegrityException();

    private static ShareItemKind ParseKind(string text) =>
        Enum.TryParse(text, ignoreCase: false, out ShareItemKind kind) && Enum.IsDefined(kind) ? kind : throw new BackupIntegrityException();

    internal sealed record InboxSeed(
        string PartitionKey,
        string RowKey,
        string OwnerId,
        string ItemKind,
        string ItemId,
        DateTimeOffset SharedAt);

    internal sealed record Outcome(long Kept, long Dropped, long Added);
}
