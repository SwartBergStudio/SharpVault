// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Time.Testing;
using SharpVault.Application.Features.KeyRotation;
using SharpVault.Domain.Audit;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.Encryption;
using SharpVault.IntegrationTests.Factories;

namespace SharpVault.IntegrationTests.ApiTests.KeyRotation;

[Collection(nameof(KeyRewrapTestGroup))]
public sealed class KeyRewrapOlderInstanceTests(KeyRewrapTestFactory factory) : KeyRewrapTestBase(factory)
{
    private const int ManyRows = 250;
    private const int Budget = 100;

    [Fact]
    [Trait("Category", "Security")]
    public async Task KeyRewrap_InstanceWithOlderVersion_WritesNothing()
    {
        var owner = await NewOwnerAsync();
        await SeedVaultAsync(owner, 3);
        Assert.Equal(DataKeyRewrapOutcome.Finished, (await RunRewrapAsync()).Outcome);
        Wraps.CurrentKeyId = NewKey;
        Assert.Equal(DataKeyRewrapOutcome.Finished, (await BuildRewrapperOnNewKey().RunOnceAsync(Token)).Outcome);
        var keysBefore = await KeyRowsAsync(owner.ObjectId);
        var leaseBefore = await ReadLeaseAsync();
        var completedBefore = await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted);
        StorageRequests.Clear();

        var older = BuildRewrapper(new TwoVersionKeyWrapProvider());
        var result = await older.RunOnceAsync(Token);

        Assert.Equal(DataKeyRewrapOutcome.Outdated, result.Outcome);
        Assert.Empty(AllWrites());
        Assert.Equal(keysBefore.OrderBy(pair => pair.Key, StringComparer.Ordinal), (await KeyRowsAsync(owner.ObjectId)).OrderBy(pair => pair.Key, StringComparer.Ordinal));
        Assert.Equal(leaseBefore?.ETag, (await ReadLeaseAsync())?.ETag);
        Assert.Equal(completedBefore, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task KeyRewrap_OlderInstanceDuringNewPass_PassContinuesForNewVersion()
    {
        var owner = await NewOwnerAsync();
        await SeedVaultAsync(owner, ManyRows);
        Assert.Equal(DataKeyRewrapOutcome.Finished, (await RunRewrapAsync()).Outcome);
        Wraps.CurrentKeyId = NewKey;
        var partial = await BuildRewrapperOnNewKey(Budget).RunOnceAsync(Token);
        Assert.Equal(DataKeyRewrapOutcome.Partial, partial.Outcome);
        var completedBefore = await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted);
        var checkpoint = (await ReadLeaseAsync())?.Value.RunId;
        StorageRequests.Clear();

        var older = await BuildRewrapper(new TwoVersionKeyWrapProvider()).RunOnceAsync(Token);

        Assert.Equal(DataKeyRewrapOutcome.Outdated, older.Outcome);
        Assert.Empty(AllWrites());
        Assert.Equal(checkpoint, (await ReadLeaseAsync())?.Value.RunId);

        var outcome = partial.Outcome;
        var rounds = 0;
        while (outcome == DataKeyRewrapOutcome.Partial && rounds++ < 5)
        {
            outcome = (await BuildRewrapperOnNewKey(Budget).RunOnceAsync(Token)).Outcome;
        }

        Assert.Equal(DataKeyRewrapOutcome.Finished, outcome);
        Assert.Equal(ManyRows + 1, await CountKeyRowsOnAsync(owner.ObjectId, NewKey));
        Assert.Equal(completedBefore + 1, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
    }
}
