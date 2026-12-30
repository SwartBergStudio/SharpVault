// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.IntegrationTests.ApiTests.Sharing;
using SharpVault.IntegrationTests.DataBackup.Support;
using SharpVault.IntegrationTests.Factories;

namespace SharpVault.IntegrationTests.DataBackup;

[Trait("Category", "Security")]
[Collection(nameof(StorageTestGroup))]
public sealed class BackupRestoreJourneyTests(ApiTestFactory factory) : SharingFunctionalTestBase(factory)
{
    [Fact]
    public async Task Journey_SecretCreatedBeforeBackup_RevealsAfterRestoreWithTheSameWrappingKey()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var secret = await NewSecretAsync();
        var revealedBefore = await OwnerRevealValueAsync(secret.Id);
        var storage = new BackupStorage(Factory.AzuriteConnectionString);
        using var harness = new BackupHarness(storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        await Factory.ResetStorageAsync(cancellationToken);
        using var restore = new RestoreHarness(storage);
        await restore.RunAsync(folder, harness.MasterKey, cancellationToken);

        var revealedAfter = await OwnerRevealValueAsync(secret.Id);

        Assert.False(string.IsNullOrEmpty(revealedBefore));
        Assert.Equal(revealedBefore, revealedAfter);
    }
}
