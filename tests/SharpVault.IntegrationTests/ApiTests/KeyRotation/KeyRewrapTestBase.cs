// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Data.Tables;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.KeyRotation;
using SharpVault.Domain.Audit;
using SharpVault.Domain.Maintenance;
using SharpVault.Dtos.Vault;
using SharpVault.Infrastructure.Encryption;
using SharpVault.Infrastructure.Storage;
using SharpVault.Infrastructure.Vaults;
using SharpVault.IntegrationTests.ApiTests.Vault;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Encryption;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Storage;
using SharpVault.IntegrationTests.Vault;

namespace SharpVault.IntegrationTests.ApiTests.KeyRotation;

public abstract class KeyRewrapTestBase : VaultTestBase
{
    protected const string OldKey = TwoVersionKeyWrapProvider.OldKeyId;
    protected const string NewKey = TwoVersionKeyWrapProvider.NewKeyId;
    protected const string DataKeyIdColumn = "DataKeyId";
    protected const string DataKeyAlgorithmColumn = "DataKeyAlgorithm";
    protected const string WrappedKeyColumn = "WrappedDataKey";

    private static int _ownerCount;

    protected KeyRewrapTestBase(KeyRewrapTestFactory factory)
        : base(factory)
    {
        RewrapFactory = factory;
        Wraps.CurrentKeyId = OldKey;
    }

    protected KeyRewrapTestFactory RewrapFactory { get; }

    protected TwoVersionKeyWrapProvider Wraps => RewrapFactory.Wraps;

    protected IServiceProvider Services => RewrapFactory.Services;

    protected static TestUser NewOwnerIdentity()
    {
        var number = Interlocked.Increment(ref _ownerCount);
        return TestUsers.User with
        {
            ObjectId = Guid.NewGuid(),
            DisplayName = $"Rewrap owner {number}",
        };
    }

    protected async Task<TestUser> NewOwnerAsync()
    {
        var owner = NewOwnerIdentity();
        await RewrapFactory.SeedUserAsync(owner, UserRows.ActiveStatus, DateTimeOffset.UtcNow, Token);
        return owner;
    }

    protected async Task<SecretDto> NewSecretAsync(TestUser owner, Guid? folderId = null) =>
        await CreateSecretAsync(ApiFor(owner), new PlaintextMarkers(), folderId);

    protected async Task<(SecretDto Secret, PlaintextMarkers Markers)> NewSecretWithMarkersAsync(TestUser owner, Guid? folderId = null)
    {
        var markers = new PlaintextMarkers();
        var secret = await CreateSecretAsync(ApiFor(owner), markers, folderId);
        return (secret, markers);
    }

    protected async Task<SecretDto> ReplaceValueAsync(TestUser owner, SecretDto secret, string newValue) =>
        Require(await ApiFor(owner).UpdateSecretAsync(secret.Id, secret.ConcurrencyToken, new UpdateSecretRequestDto
        {
            Type = SecretTypeDto.Login,
            Name = secret.Name ?? string.Empty,
            ReplaceValue = true,
            Value = newValue,
        }));

    protected async Task<SecretDto> RenameAsync(TestUser owner, SecretDto secret, string name) =>
        Require(await ApiFor(owner).UpdateSecretAsync(secret.Id, secret.ConcurrencyToken, new UpdateSecretRequestDto
        {
            Type = SecretTypeDto.Login,
            Name = name,
        }));

    protected async Task<string> RevealValueAsync(TestUser owner, Guid secretId) =>
        Require(await ApiFor(owner).RevealSecretAsync(secretId, new RevealSecretRequestDto
        {
            Field = RevealFieldDto.Value,
            Intent = RevealIntentDto.View,
        })).Value;

    protected async Task<IReadOnlyList<SecretVersionDto>> HistoryAsync(TestUser owner, Guid secretId) =>
        Require(await ApiFor(owner).ListHistoryAsync(secretId)).Items;

    protected async Task<string> RevealVersionValueAsync(TestUser owner, Guid secretId, Guid versionId) =>
        Require(await ApiFor(owner).RevealVersionAsync(secretId, versionId, new RevealVersionRequestDto
        {
            Intent = RevealIntentDto.View,
        })).Value;

    protected async Task<IReadOnlyList<string>> FolderNamesAsync(TestUser owner) =>
        Require(await ApiFor(owner).ListFoldersAsync()).Items.Select(folder => folder.Name ?? string.Empty).ToList();

    protected async Task<FolderDto> NewFolderAsync(TestUser owner, string name) =>
        Require(await ApiFor(owner).CreateFolderAsync(new CreateFolderRequestDto { Name = name }));

    protected async Task<SeededVault> SeedVaultAsync(TestUser owner, int secretCount, int folderCount = 0) =>
        await VaultSeeder.SeedAsync(RewrapFactory, owner.ObjectId, secretCount, folderCount, Token);

    protected async Task<IReadOnlyDictionary<string, string?>> KeyRowsAsync(Guid owner)
    {
        var rows = new Dictionary<string, string?>(StringComparer.Ordinal);
        var filter = TableClient.CreateQueryFilter($"PartitionKey eq {VaultKeys.PartitionKey(owner)}");
        await foreach (var row in VaultsTable.QueryAsync<TableEntity>(filter, cancellationToken: Token))
        {
            if (IsKeyRow(row.RowKey))
            {
                rows[row.RowKey] = row.GetString(DataKeyIdColumn);
            }
        }

        return rows;
    }

    protected async Task<string?> DataKeyIdOfSecretAsync(Guid owner, Guid secretId) =>
        (await KeyRowsAsync(owner)).GetValueOrDefault(VaultKeys.SecretRowKey(secretId, recycled: false));

    protected async Task<string?> DataKeyIdOfRecycledSecretAsync(Guid owner, Guid secretId) =>
        (await KeyRowsAsync(owner)).GetValueOrDefault(VaultKeys.SecretRowKey(secretId, recycled: true));

    protected async Task<string?> DataKeyIdOfKeyRingAsync(Guid owner) =>
        (await KeyRowsAsync(owner)).GetValueOrDefault(VaultKeys.KeyRingRowKey);

    protected async Task<IReadOnlyList<string>> AllKeyIdsAsync(IEnumerable<TestUser> owners)
    {
        var ids = new List<string>();
        foreach (var owner in owners)
        {
            ids.AddRange((await KeyRowsAsync(owner.ObjectId)).Values.OfType<string>());
        }

        return ids;
    }

    protected async Task<int> CountKeyRowsOnAsync(Guid owner, string keyId)
    {
        var rows = await KeyRowsAsync(owner);
        return rows.Values.Count(value => value == keyId);
    }

    protected async Task<DataKeyRewrapResult> RunRewrapAsync() =>
        await Services.GetRequiredService<IDataKeyRewrapper>().RunOnceAsync(Token);

    protected DataKeyRewrapper BuildRewrapper(
        TwoVersionKeyWrapProvider? keySource = null,
        IMaintenanceLeaseStore? leases = null,
        IWrappedKeyStore? wrappedKeys = null,
        IAuditLog? audit = null,
        TimeProvider? time = null,
        int? maxKeysPerRun = null,
        TimeSpan? recheckInterval = null)
    {
        var defaults = new KeyRewrapOptions();
        var options = new KeyRewrapOptions
        {
            MaxKeysPerRun = maxKeysPerRun ?? defaults.MaxKeysPerRun,
            RecheckInterval = recheckInterval ?? defaults.RecheckInterval,
        };
        var arguments = new List<object> { Options.Create(options) };
        if (keySource is not null)
        {
            arguments.Add(new WrappingKeyProbe(keySource));
            arguments.Add(new EnvelopeEncryptor(keySource, Services.GetRequiredService<ILogger<EnvelopeEncryptor>>()));
        }

        AddIfProvided(arguments, leases);
        AddIfProvided(arguments, wrappedKeys);
        AddIfProvided(arguments, audit);
        AddIfProvided(arguments, time);
        return ActivatorUtilities.CreateInstance<DataKeyRewrapper>(Services, arguments.ToArray());
    }

    protected DataKeyRewrapper BuildRewrapperOnNewKey(int? maxKeysPerRun = null, TimeProvider? time = null, TimeSpan? recheckInterval = null) =>
        BuildRewrapper(Wraps, maxKeysPerRun: maxKeysPerRun, time: time, recheckInterval: recheckInterval);

    protected Task<Versioned<MaintenanceLease>?> ReadLeaseAsync() =>
        Services.GetRequiredService<IMaintenanceLeaseStore>().GetAsync(DataKeyRewrapper.LeaseName, Token);

    protected async Task<IReadOnlyList<TableEntity>> AuditRowsOfAsync(AuditEventType eventType)
    {
        var name = eventType.ToString();
        return [.. (await ListAuditRowsAsync()).Where(row => row.GetString("EventType") == name)];
    }

    protected async Task<int> CountAuditAsync(AuditEventType eventType) => (await AuditRowsOfAsync(eventType)).Count;

    protected IReadOnlyList<RecordedStorageRequest> WritesTo(string tableName) =>
        [.. StorageRequests.Requests.Where(request => request.Method != "GET" && request.Path.Contains(tableName, StringComparison.Ordinal))];

    protected IReadOnlyList<RecordedStorageRequest> AllWrites() =>
        [.. StorageRequests.Requests.Where(request => request.Method != "GET")];

    protected async Task<TableEntity> ReadVaultRowAsync(Guid owner, string rowKey) =>
        (await VaultsTable.GetEntityIfExistsAsync<TableEntity>(VaultKeys.PartitionKey(owner), rowKey, cancellationToken: Token)).Value
        ?? throw new InvalidOperationException($"The vault row {rowKey} does not exist.");

    protected static string RowKeyOf(WrappedKeyRow row) => row.Kind switch
    {
        WrappedKeyRowKind.KeyRing => VaultKeys.KeyRingRowKey,
        WrappedKeyRowKind.Secret => VaultKeys.SecretRowKey(row.ItemId!.Value, recycled: false),
        _ => VaultKeys.SecretRowKey(row.ItemId!.Value, recycled: true),
    };

    protected static bool IsKeyRow(string rowKey) =>
        rowKey == VaultKeys.KeyRingRowKey
        || rowKey.StartsWith(VaultKeys.SecretPrefix, StringComparison.Ordinal)
        || rowKey.StartsWith(VaultKeys.RecycledSecretPrefix, StringComparison.Ordinal);

    private static void AddIfProvided(List<object> arguments, object? value)
    {
        if (value is not null)
        {
            arguments.Add(value);
        }
    }
}
