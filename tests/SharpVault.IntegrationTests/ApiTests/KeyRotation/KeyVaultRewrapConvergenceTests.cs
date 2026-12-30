// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Cryptography;
using Azure.Data.Tables;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SharpVault.Application.Features.KeyRotation;
using SharpVault.Infrastructure.Encryption;
using SharpVault.Infrastructure.Vaults;
using SharpVault.Infrastructure.Encryption.KeyVault;
using SharpVault.IntegrationTests.ApiTests.Vault;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Encryption;

using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Storage;
using SharpVault.IntegrationTests.Vault;

namespace SharpVault.IntegrationTests.ApiTests.KeyRotation;

[Collection(nameof(KeyVaultRewrapTestGroup))]
public sealed class KeyVaultRewrapConvergenceTests(KeyVaultRewrapTestFactory factory) : VaultTestBase(factory)
{
    private KeyVaultRewrapTestFactory RewrapFactory => (KeyVaultRewrapTestFactory)Factory;

    private const int SecretCount = 3;
    private const int DataKeyLength = 32;
    private const string DataKeyIdColumn = "DataKeyId";

    private static readonly string OldKeyId = TwoVersionKeyVault.KeyId + "/v1";
    private static readonly string NewKeyId = TwoVersionKeyVault.KeyId + "/v2";

    [Fact]
    [Trait("Category", "Security")]
    public async Task Rewrap_InstanceStillOnRetiredVersion_WritesNothingThenConvergesAfterRefresh()
    {
        var owner = TestUsers.User with { ObjectId = Guid.NewGuid(), DisplayName = "Key Vault rewrap owner" };
        await Factory.SeedUserAsync(owner, UserRows.ActiveStatus, DateTimeOffset.UtcNow, Token);
        await VaultSeeder.SeedAsync(Factory, owner.ObjectId, SecretCount, 0, Token);
        var older = RewrapFactory.KeyWrapProvider;
        Assert.Equal(DataKeyRewrapOutcome.Finished, (await RewrapWithAsync(older)).Outcome);

        RewrapFactory.Vault.Rotate();
        var newer = RewrapFactory.NewInstance();
        Assert.Equal(DataKeyRewrapOutcome.Finished, (await RewrapWithAsync(newer)).Outcome);
        var rowsAfterNewer = await KeyRowsAsync(owner.ObjectId);
        Assert.All(rowsAfterNewer.Values, value => Assert.Equal(NewKeyId, value));
        StorageRequests.Clear();

        var outdated = await RewrapWithAsync(older);

        Assert.Equal(DataKeyRewrapOutcome.Outdated, outdated.Outcome);
        Assert.Empty(AllWrites());
        Assert.Equal(rowsAfterNewer, await KeyRowsAsync(owner.ObjectId));

        RewrapFactory.Clock.Advance(TimeSpan.FromHours(1));
        var converged = await RewrapWithAsync(older);
        var refreshed = await older.WrapAsync(RandomNumberGenerator.GetBytes(DataKeyLength), Token);

        Assert.Equal(NewKeyId, refreshed.KeyId);
        Assert.Contains(converged.Outcome, new[] { DataKeyRewrapOutcome.Idle, DataKeyRewrapOutcome.Finished });
        var rowsAfterRefresh = await KeyRowsAsync(owner.ObjectId);
        Assert.NotEmpty(rowsAfterRefresh);
        Assert.All(rowsAfterRefresh.Values, value => Assert.Equal(NewKeyId, value));
        Assert.DoesNotContain(OldKeyId, rowsAfterRefresh.Values);
    }

    private async Task<DataKeyRewrapResult> RewrapWithAsync(KeyVaultKeyWrapProvider keySource) =>
        await ActivatorUtilities.CreateInstance<DataKeyRewrapper>(
                Factory.Services,
                Options.Create(new KeyRewrapOptions()),
                new WrappingKeyProbe(keySource),
                new EnvelopeEncryptor(keySource, Factory.Services.GetRequiredService<ILogger<EnvelopeEncryptor>>()),
                RewrapFactory.Clock)
            .RunOnceAsync(Token);

    private async Task<Dictionary<string, string?>> KeyRowsAsync(Guid owner)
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

    private IReadOnlyList<RecordedStorageRequest> AllWrites() =>
        [.. StorageRequests.Requests.Where(request => request.Method != "GET")];

    private static bool IsKeyRow(string rowKey) =>
        rowKey == VaultKeys.KeyRingRowKey
        || rowKey.StartsWith(VaultKeys.SecretPrefix, StringComparison.Ordinal)
        || rowKey.StartsWith(VaultKeys.RecycledSecretPrefix, StringComparison.Ordinal);
}
