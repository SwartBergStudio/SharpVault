// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Data.Tables;
using SharpVault.Application.Features.KeyRotation;
using SharpVault.Domain.Maintenance;
using SharpVault.Infrastructure.Maintenance;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.ApiTests;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;

namespace SharpVault.IntegrationTests.Storage;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class MaintenanceLeaseStoreTests(ApiTestFactory factory) : BaseIntegrationTest(factory)
{
    private const string Holder = "rewrap-instance";
    private const string RetiredTargets = "https://kv.test/keys/kek/v0\nhttps://kv.test/keys/kek/v1";
    private const string RunTarget = "https://kv.test/keys/kek/v2";
    private const string CompletedTarget = "https://kv.test/keys/kek/v1";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly TimeSpan Duration = TimeSpan.FromMinutes(5);

    private TableMaintenanceLeaseStore Store => new(Factory.StorageAdminClient, TimeProvider.System);

    private TableClient Maintenance => GetTableClient(TableNames.Maintenance);

    [Fact]
    public async Task MaintenanceLeaseStore_RetiredTargets_SurviveAcquireRenewRelease()
    {
        var acquired = await Store.TryAcquireAsync(DataKeyRewrapper.LeaseName, Holder, Duration, Token);
        var lease = acquired!.Value;
        lease.RunId = Guid.NewGuid();
        lease.AfterUserId = Guid.NewGuid();
        lease.RunStartedAt = new DateTimeOffset(2027, 1, 4, 8, 0, 0, TimeSpan.Zero);
        lease.LastCompletedAt = new DateTimeOffset(2027, 1, 3, 8, 0, 0, TimeSpan.Zero);
        lease.RunTarget = RunTarget;
        lease.CompletedTarget = CompletedTarget;
        lease.RetiredTargets = RetiredTargets;
        lease.PassRewrapped = 11;
        lease.PassConflicts = 2;
        lease.PassSkippedOwners = 3;
        lease.PassUnreadable = 4;

        var renewed = await Store.RenewAsync(lease, acquired.ETag, Duration, Token);
        var afterRenew = await Store.GetAsync(DataKeyRewrapper.LeaseName, Token);
        await Store.ReleaseAsync(afterRenew!.Value, afterRenew.ETag, Token);
        var afterRelease = await Store.GetAsync(DataKeyRewrapper.LeaseName, Token);

        Assert.NotNull(renewed);
        AssertPassFields(lease, afterRenew.Value);
        AssertPassFields(lease, afterRelease!.Value);
    }

    [Fact]
    public async Task MaintenanceLeaseStore_OldRowWithoutNewFields_Loads()
    {
        await Maintenance.AddEntityAsync(new TableEntity(MaintenanceKeys.PartitionKey, DataKeyRewrapper.LeaseName)
        {
            ["Holder"] = "instance-before-the-upgrade",
            ["ExpiresAt"] = DateTimeOffset.UtcNow.AddMinutes(-1),
        }, Token);

        var loaded = await Store.GetAsync(DataKeyRewrapper.LeaseName, Token);
        var acquired = await Store.TryAcquireAsync(DataKeyRewrapper.LeaseName, Holder, Duration, Token);

        Assert.NotNull(loaded);
        Assert.Equal("instance-before-the-upgrade", loaded.Value.Holder);
        Assert.Null(loaded.Value.RunId);
        Assert.Null(loaded.Value.RetiredTargets);
        Assert.Null(loaded.Value.CompletedTarget);
        Assert.Null(loaded.Value.PassRewrapped);
        Assert.NotNull(acquired);
        Assert.Equal(Holder, acquired.Value.Holder);
    }

    [Fact]
    public async Task MaintenanceLeaseStore_MissingLease_ReadsAsNull()
    {
        Assert.Null(await Store.GetAsync(DataKeyRewrapper.LeaseName, Token));
    }

    private static void AssertPassFields(MaintenanceLease expected, MaintenanceLease actual)
    {
        Assert.Equal(expected.RunId, actual.RunId);
        Assert.Equal(expected.AfterUserId, actual.AfterUserId);
        Assert.Equal(expected.RunStartedAt, actual.RunStartedAt);
        Assert.Equal(expected.LastCompletedAt, actual.LastCompletedAt);
        Assert.Equal(expected.RunTarget, actual.RunTarget);
        Assert.Equal(expected.CompletedTarget, actual.CompletedTarget);
        Assert.Equal(expected.RetiredTargets, actual.RetiredTargets);
        Assert.Equal(expected.PassRewrapped, actual.PassRewrapped);
        Assert.Equal(expected.PassConflicts, actual.PassConflicts);
        Assert.Equal(expected.PassSkippedOwners, actual.PassSkippedOwners);
        Assert.Equal(expected.PassUnreadable, actual.PassUnreadable);
    }
}
