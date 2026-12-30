// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Data.Tables;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.DataBackup.Factories;
using SharpVault.IntegrationTests.DataBackup.Support;

namespace SharpVault.IntegrationTests.DataBackup;

[Trait("Category", "Security")]
[Collection(nameof(BackupStorageGroup))]
public sealed class BackupRestoreStartupTests(BackupStorageFixture fixture) : BackupStorageTest(fixture)
{
    [Fact]
    public async Task ApiStart_RestoreMarkerIncomplete_RefusesToStart()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await Storage.AddAsync(TableNames.Maintenance, RestoreStorage.MarkerFor(Guid.NewGuid(), completed: false), cancellationToken);
        var check = new RestoreMarkerStartupCheck(new TableServiceClient(Storage.ConnectionString));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => check.StartAsync(cancellationToken));

        Assert.Contains("restore", refused.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ApiStart_RestoreMarkerComplete_Starts()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await Storage.AddAsync(TableNames.Maintenance, RestoreStorage.MarkerFor(Guid.NewGuid(), completed: true), cancellationToken);
        var check = new RestoreMarkerStartupCheck(new TableServiceClient(Storage.ConnectionString));

        await check.StartAsync(cancellationToken);
    }

    [Fact]
    public async Task ApiStart_NoMarkerRow_Starts()
    {
        var check = new RestoreMarkerStartupCheck(new TableServiceClient(Storage.ConnectionString));

        await check.StartAsync(TestContext.Current.CancellationToken);
    }
}
