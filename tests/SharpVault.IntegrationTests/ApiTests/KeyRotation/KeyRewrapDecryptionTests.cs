// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Features.KeyRotation;
using SharpVault.Domain.Audit;
using SharpVault.Dtos.Vault;
using SharpVault.Infrastructure.Storage;
using SharpVault.Infrastructure.Vaults;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Vault;

namespace SharpVault.IntegrationTests.ApiTests.KeyRotation;

[Collection(nameof(KeyRewrapTestGroup))]
public sealed class KeyRewrapDecryptionTests(KeyRewrapTestFactory factory) : KeyRewrapTestBase(factory)
{
    private const string SecondValue = "SV-VALUE-second-revision";
    private static readonly string[] ExpectedFolderNames = ["Finance archive", "Travel"];
    private const string ThirdValue = "SV-VALUE-third-revision";

    [Fact]
    [Trait("Category", "Security")]
    public async Task KeyRewrap_SecretWithHistory_AllVersionsDecrypt()
    {
        var owner = await NewOwnerAsync();
        var (secret, markers) = await NewSecretWithMarkersAsync(owner);
        var second = await ReplaceValueAsync(owner, secret, SecondValue);
        await ReplaceValueAsync(owner, second, ThirdValue);
        var before = await VersionValuesAsync(owner, secret.Id);
        Assert.Equal(new[] { markers.Value, SecondValue }.Order(StringComparer.Ordinal), before.Order(StringComparer.Ordinal));
        Wraps.CurrentKeyId = NewKey;

        var result = await RunRewrapAsync();

        Assert.Equal(DataKeyRewrapOutcome.Finished, result.Outcome);
        Assert.Equal(NewKey, await DataKeyIdOfSecretAsync(owner.ObjectId, secret.Id));
        Assert.Equal(ThirdValue, await RevealValueAsync(owner, secret.Id));
        var after = await VersionValuesAsync(owner, secret.Id);
        Assert.Equal(before.Order(StringComparer.Ordinal), after.Order(StringComparer.Ordinal));
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task KeyRewrap_KeyRing_FolderNamesDecrypt()
    {
        var owner = await NewOwnerAsync();
        await NewFolderAsync(owner, "Finance archive");
        await NewFolderAsync(owner, "Travel");
        await NewSecretAsync(owner);
        var namesBefore = await FolderNamesAsync(owner);
        Wraps.CurrentKeyId = NewKey;

        var result = await RunRewrapAsync();

        Assert.Equal(DataKeyRewrapOutcome.Finished, result.Outcome);
        Assert.Equal(NewKey, await DataKeyIdOfKeyRingAsync(owner.ObjectId));
        var namesAfter = await FolderNamesAsync(owner);
        Assert.Equal(ExpectedFolderNames.Order(StringComparer.Ordinal), namesAfter.Order(StringComparer.Ordinal));
        Assert.Equal(namesBefore.Order(StringComparer.Ordinal), namesAfter.Order(StringComparer.Ordinal));
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task KeyRewrap_RecycledSecret_RestoresAndDecrypts()
    {
        var owner = await NewOwnerAsync();
        var (secret, markers) = await NewSecretWithMarkersAsync(owner);
        using (var deleted = await ApiFor(owner).DeleteSecretAsync(secret.Id, secret.ConcurrencyToken))
        {
            Assert.True(deleted.IsSuccessStatusCode);
        }

        Wraps.CurrentKeyId = NewKey;
        var result = await RunRewrapAsync();

        Assert.Equal(DataKeyRewrapOutcome.Finished, result.Outcome);
        Assert.Equal(NewKey, await DataKeyIdOfRecycledSecretAsync(owner.ObjectId, secret.Id));
        var restored = Require(await ApiFor(owner).RestoreRecycledSecretAsync(secret.Id));
        Assert.Equal(markers.Name, restored.Name);
        Assert.Equal(markers.Value, await RevealValueAsync(owner, secret.Id));
        Assert.Equal(NewKey, await DataKeyIdOfSecretAsync(owner.ObjectId, secret.Id));
    }

    private async Task<IReadOnlyList<string>> VersionValuesAsync(TestUser owner, Guid secretId)
    {
        var values = new List<string>();
        foreach (var version in await HistoryAsync(owner, secretId))
        {
            values.Add(await RevealVersionValueAsync(owner, secretId, version.VersionId));
        }

        return values;
    }
}
