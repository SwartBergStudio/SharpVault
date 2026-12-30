// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Text;
using Azure.Data.Tables;
using SharpVault.Infrastructure.Storage;
using SharpVault.Infrastructure.Transfers;

namespace SharpVault.IntegrationTests.DataBackup.Support;

public static class BackupSeed
{
    public const string Marker = "SvB9Marker7c1e";
    public const string KeyIdColumn = "DataKeyId";
    public const string SecretRowPrefix = "s_";
    public const string RecycledRowPrefix = "bs_";

    private const string UserPartition = "users";
    private const string SettingsPartition = "settings";
    private const string AuditPartition = "audit";
    private const string ValueColumn = "Value";

    public static readonly byte[] MarkerBytes = Encoding.UTF8.GetBytes(Marker);

    public static TableEntity Row(string partition, string rowKey, string? keyId = null)
    {
        var entity = new TableEntity(partition, rowKey) { [ValueColumn] = "value-" + rowKey };
        if (keyId is not null)
        {
            entity[KeyIdColumn] = keyId;
        }

        return entity;
    }

    public static TableEntity Job(Guid id, string state, bool cleanupPending = false) =>
        new(TransferKeys.TransferPartition, TransferKeys.JobRowKey(id))
        {
            ["State"] = state,
            ["CleanupPending"] = cleanupPending,
        };

    public static async Task SeedBasicAsync(BackupStorage storage, CancellationToken cancellationToken)
    {
        await storage.AddAsync(TableNames.Users, Row(UserPartition, "user-basic"), cancellationToken);
        await storage.AddManyAsync(TableNames.Settings, [Row(SettingsPartition, "one", "key-1"), Row(SettingsPartition, "two", "key-1")], cancellationToken);
        await storage.AddManyAsync(TableNames.Vaults, [Row("owner-a", "s_one", "key-1"), Row("owner-a", "s_two", "key-1")], cancellationToken);
    }

    public static async Task SeedMarkersAsync(BackupStorage storage, CancellationToken cancellationToken)
    {
        await storage.AddAsync(
            TableNames.Users,
            new TableEntity(UserPartition, "user-marked")
            {
                ["Email"] = Marker + "@example.test",
                ["DisplayName"] = "Name " + Marker,
            },
            cancellationToken);
        await storage.AddAsync(
            TableNames.AuditLog,
            new TableEntity(AuditPartition, "audit-marked") { ["Reason"] = "Leaver reason " + Marker },
            cancellationToken);
        await storage.AddAsync(
            TableNames.Settings,
            new TableEntity(SettingsPartition, "setting-marked") { ["Field" + Marker] = "value" },
            cancellationToken);
    }
}
