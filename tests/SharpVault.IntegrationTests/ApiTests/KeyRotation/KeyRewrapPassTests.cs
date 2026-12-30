// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure;
using Azure.Data.Tables;
using Microsoft.Extensions.DependencyInjection;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.KeyRotation;
using SharpVault.Domain.Audit;
using SharpVault.Domain.Transfers;
using SharpVault.Domain.Users;
using SharpVault.Infrastructure.Storage;
using SharpVault.Infrastructure.Vaults;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Encryption;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Support;

namespace SharpVault.IntegrationTests.ApiTests.KeyRotation;

[Collection(nameof(KeyRewrapTestGroup))]
public sealed class KeyRewrapPassTests(KeyRewrapTestFactory factory) : KeyRewrapTestBase(factory)
{
    private const int ThreeHundredRows = 250;
    private const int HundredRows = 100;
    private const int MaxRounds = 10;

    [Fact]
    public async Task KeyRewrap_TwoVersions_AllRowsMovedAndAudited()
    {
        var first = await NewOwnerAsync();
        var second = await NewOwnerAsync();
        var edited = await NewSecretAsync(first);
        await ReplaceValueAsync(first, edited, "second value");
        await NewSecretAsync(second);
        var keyRowsBefore = (await KeyRowsAsync(first.ObjectId)).Count + (await KeyRowsAsync(second.ObjectId)).Count;
        Wraps.CurrentKeyId = NewKey;

        var result = await RunRewrapAsync();

        Assert.Equal(DataKeyRewrapOutcome.Finished, result.Outcome);
        Assert.Equal(keyRowsBefore, result.Rewrapped);
        Assert.Equal(keyRowsBefore, await CountKeyRowsOnAsync(first.ObjectId, NewKey) + await CountKeyRowsOnAsync(second.ObjectId, NewKey));
        Assert.Equal(1, await CountAuditAsync(AuditEventType.DataKeysRewrapped));
        var completed = await AuditRowsOfAsync(AuditEventType.DataKeyRewrapCompleted);
        Assert.Single(completed);
        Assert.Equal(NewKey, completed[0].GetString("TargetId"));
    }

    [Fact]
    public async Task KeyRewrap_MaxKeysPerRun_ResumesNextRun()
    {
        var owner = await NewOwnerAsync();
        await SeedVaultAsync(owner, ThreeHundredRows);
        Wraps.CurrentKeyId = NewKey;

        var first = await BuildRewrapperOnNewKey(HundredRows).RunOnceAsync(Token);
        Assert.Equal(DataKeyRewrapOutcome.Partial, first.Outcome);
        Assert.Equal(HundredRows, first.Rewrapped);
        Assert.Equal(0, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));

        var second = await BuildRewrapperOnNewKey(HundredRows).RunOnceAsync(Token);
        Assert.Equal(DataKeyRewrapOutcome.Partial, second.Outcome);
        Assert.Equal(HundredRows, second.Rewrapped);
        Assert.Equal(0, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));

        var third = await BuildRewrapperOnNewKey(HundredRows).RunOnceAsync(Token);
        Assert.Equal(DataKeyRewrapOutcome.Finished, third.Outcome);
        Assert.Equal(ThreeHundredRows + 1 - (2 * HundredRows), third.Rewrapped);
        Assert.Equal(1, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
        Assert.Equal(ThreeHundredRows + 1, await CountKeyRowsOnAsync(owner.ObjectId, NewKey));
    }

    [Fact]
    public async Task KeyRewrap_BudgetStopsMidUsers_OwnersAfterCheckpointNotSkipped()
    {
        var big = await NewOwnerAsync();
        await SeedVaultAsync(big, ThreeHundredRows);
        var others = new[] { await NewOwnerAsync(), await NewOwnerAsync(), await NewOwnerAsync() };
        foreach (var other in others)
        {
            await SeedVaultAsync(other, 2);
        }

        var expectedRows = ThreeHundredRows + 1 + others.Length * 3;
        Wraps.CurrentKeyId = NewKey;
        var rewrapped = 0;
        var skipped = 0;
        var result = new DataKeyRewrapResult(DataKeyRewrapOutcome.Partial, 0, 0, 0, 0);
        for (var round = 0; round < MaxRounds && result.Outcome == DataKeyRewrapOutcome.Partial; round++)
        {
            result = await BuildRewrapperOnNewKey(HundredRows).RunOnceAsync(Token);
            rewrapped += result.Rewrapped;
            skipped += result.SkippedOwners;
        }

        Assert.Equal(DataKeyRewrapOutcome.Finished, result.Outcome);
        Assert.Equal(0, skipped);
        Assert.Equal(expectedRows, rewrapped);
        foreach (var other in others)
        {
            Assert.Equal(3, await CountKeyRowsOnAsync(other.ObjectId, NewKey));
        }
    }

    [Fact]
    public async Task KeyRewrap_OwnerEditBetweenReadAndWrite_ConflictKeepsEditAndNotComplete()
    {
        var owner = await NewOwnerAsync();
        var (secret, _) = await NewSecretWithMarkersAsync(owner);
        var edited = false;
        var store = new HookedWrappedKeyStore(Services.GetRequiredService<IWrappedKeyStore>());
        store.BeforeReplace = async row =>
        {
            if (edited || row.ItemId != secret.Id || row.Kind != WrappedKeyRowKind.Secret)
            {
                return;
            }

            edited = true;
            await RenameAsync(owner, secret, "Renamed by the owner");
        };
        Wraps.CurrentKeyId = NewKey;

        var result = await BuildRewrapper(Wraps, wrappedKeys: store).RunOnceAsync(Token);

        Assert.True(edited);
        Assert.Equal(1, result.Conflicts);
        Assert.Equal(OldKey, await DataKeyIdOfSecretAsync(owner.ObjectId, secret.Id));
        Assert.Equal(0, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
        Assert.Null((await ReadLeaseAsync())?.Value.CompletedTarget);
        Assert.Equal("Renamed by the owner", Require(await ApiFor(owner).GetSecretAsync(secret.Id)).Name);

        var retry = await RunRewrapAsync();

        Assert.Equal(DataKeyRewrapOutcome.Finished, retry.Outcome);
        Assert.Equal(NewKey, await DataKeyIdOfSecretAsync(owner.ObjectId, secret.Id));
        Assert.Equal("Renamed by the owner", Require(await ApiFor(owner).GetSecretAsync(secret.Id)).Name);
        Assert.Equal(1, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
    }

    [Fact]
    public async Task KeyRewrap_ConflictInEarlierRun_LaterRunDoesNotComplete()
    {
        var owners = new[] { await NewOwnerAsync(), await NewOwnerAsync() }.OrderBy(user => user.ObjectId.ToString("N"), StringComparer.Ordinal).ToList();
        var owner = owners[0];
        await SeedVaultAsync(owner, 3);
        await SeedVaultAsync(owners[1], ThreeHundredRows);
        var conflicted = false;
        var store = new HookedWrappedKeyStore(Services.GetRequiredService<IWrappedKeyStore>());
        store.BeforeReplace = async row =>
        {
            if (conflicted)
            {
                return;
            }

            conflicted = true;
            await VaultsTable.UpdateEntityAsync(
                new TableEntity(VaultKeys.PartitionKey(owner.ObjectId), RowKeyOf(row)) { ["TouchedBy"] = "owner" },
                ETag.All,
                TableUpdateMode.Merge,
                Token);
        };
        Wraps.CurrentKeyId = NewKey;

        var first = await BuildRewrapper(Wraps, wrappedKeys: store, maxKeysPerRun: HundredRows).RunOnceAsync(Token);
        Assert.Equal(DataKeyRewrapOutcome.Partial, first.Outcome);
        Assert.Equal(1, first.Conflicts);
        store.BeforeReplace = null;

        var second = await BuildRewrapperOnNewKey().RunOnceAsync(Token);
        Assert.Equal(DataKeyRewrapOutcome.Finished, second.Outcome);
        Assert.Equal(0, second.Conflicts);
        Assert.Equal(0, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
        Assert.Null((await ReadLeaseAsync())?.Value.CompletedTarget);

        var third = await RunRewrapAsync();
        Assert.Equal(DataKeyRewrapOutcome.Finished, third.Outcome);
        Assert.Equal(0, third.Conflicts);
        Assert.Equal(1, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
    }

    [Fact]
    public async Task KeyRewrap_ProviderTransientFailure_StopsKeepsCheckpointResumes()
    {
        var owner = await NewOwnerAsync();
        await SeedVaultAsync(owner, 5);
        Wraps.CurrentKeyId = NewKey;
        Wraps.ThrottleUnwrapsAfter(2);

        var stopped = await RunRewrapAsync();

        Assert.Equal(DataKeyRewrapOutcome.Stopped, stopped.Outcome);
        Assert.Equal(2, stopped.Rewrapped);
        Assert.Equal(2, await CountKeyRowsOnAsync(owner.ObjectId, NewKey));
        var checkpoint = (await ReadLeaseAsync())?.Value;
        Assert.NotNull(checkpoint?.RunId);
        Assert.Equal(NewKey, checkpoint.RunTarget);
        Assert.Equal(0, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
        Assert.Equal(1, await CountAuditAsync(AuditEventType.DataKeysRewrapped));

        Wraps.StopThrottling();
        var resumed = await RunRewrapAsync();

        Assert.Equal(DataKeyRewrapOutcome.Finished, resumed.Outcome);
        Assert.Equal(4, resumed.Rewrapped);
        Assert.Equal(6, await CountKeyRowsOnAsync(owner.ObjectId, NewKey));
        Assert.Equal(1, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
    }

    [Fact]
    public async Task KeyRewrap_UnreadableRow_PassEndsWithIncompleteAuditAndNoCompletedAudit()
    {
        var owner = await NewOwnerAsync();
        var (secret, _) = await NewSecretWithMarkersAsync(owner);
        await NewSecretAsync(owner);
        await TamperWrappedKeyAsync(owner, VaultKeys.SecretRowKey(secret.Id, recycled: false));
        Wraps.CurrentKeyId = NewKey;

        var result = await RunRewrapAsync();

        Assert.Equal(DataKeyRewrapOutcome.Finished, result.Outcome);
        Assert.Equal(1, result.Unreadable);
        Assert.Equal(0, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
        var incomplete = await AuditRowsOfAsync(AuditEventType.DataKeyRewrapIncomplete);
        Assert.Single(incomplete);
        Assert.Equal(KeyRewrapText.Incomplete(1), incomplete[0].GetString("Reason"));
        Assert.Equal(OldKey, await DataKeyIdOfSecretAsync(owner.ObjectId, secret.Id));
        Assert.Equal(NewKey, (await ReadLeaseAsync())?.Value.CompletedTarget);

        var recheck = await RunRewrapAsync();

        Assert.Equal(DataKeyRewrapOutcome.Idle, recheck.Outcome);
        Assert.Equal(1, await CountAuditAsync(AuditEventType.DataKeyRewrapIncomplete));
    }

    [Fact]
    public async Task KeyRewrap_EmptyWrappedKey_CountedUnreadable()
    {
        var owner = await NewOwnerAsync();
        var (secret, _) = await NewSecretWithMarkersAsync(owner);
        await VaultsTable.UpdateEntityAsync(
            new TableEntity(VaultKeys.PartitionKey(owner.ObjectId), VaultKeys.SecretRowKey(secret.Id, recycled: false))
            {
                [WrappedKeyColumn] = Array.Empty<byte>(),
            },
            ETag.All,
            TableUpdateMode.Merge,
            Token);
        Wraps.CurrentKeyId = NewKey;

        var result = await RunRewrapAsync();

        Assert.Equal(1, result.Unreadable);
        Assert.Equal(OldKey, await DataKeyIdOfSecretAsync(owner.ObjectId, secret.Id));
        Assert.Equal(1, await CountAuditAsync(AuditEventType.DataKeyRewrapIncomplete));
        Assert.Equal(0, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
    }

    [Fact]
    public async Task KeyRewrap_AuditFailure_PassResumable()
    {
        var owner = await NewOwnerAsync();
        await SeedVaultAsync(owner, 3);
        Wraps.CurrentKeyId = NewKey;
        var audit = new SelectiveAuditLog(Services.GetRequiredService<IAuditLog>())
        {
            ShouldFail = entry => entry.EventType is AuditEventType.DataKeysRewrapped or AuditEventType.DataKeyRewrapCompleted,
        };

        await Assert.ThrowsAsync<RequestFailedException>(() => BuildRewrapper(Wraps, audit: audit).RunOnceAsync(Token));

        Assert.Equal(4, await CountKeyRowsOnAsync(owner.ObjectId, NewKey));
        Assert.NotNull((await ReadLeaseAsync())?.Value.RunId);
        Assert.Null((await ReadLeaseAsync())?.Value.CompletedTarget);

        var resumed = await RunRewrapAsync();

        Assert.Equal(DataKeyRewrapOutcome.Finished, resumed.Outcome);
        Assert.Equal(1, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
    }

    [Fact]
    public async Task KeyRewrap_LeaseLostMidRun_StopsWritesAndAudits()
    {
        var owner = await NewOwnerAsync();
        await SeedVaultAsync(owner, 150);
        Wraps.CurrentKeyId = NewKey;
        StorageRequests.Clear();
        var leases = new RenewFailsAfterFirstLeaseStore(Services.GetRequiredService<IMaintenanceLeaseStore>());

        var result = await BuildRewrapper(Wraps, leases: leases).RunOnceAsync(Token);

        Assert.Equal(DataKeyRewrapOutcome.Stopped, result.Outcome);
        Assert.Equal(HundredRows, WritesTo(TableNames.Vaults).Count);
        Assert.Equal(HundredRows, await CountKeyRowsOnAsync(owner.ObjectId, NewKey));
        Assert.Equal(0, await CountAuditAsync(AuditEventType.DataKeysRewrapped));
        Assert.Equal(0, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
    }

    [Fact]
    public async Task KeyRewrap_VersionChangesMidRun_NothingWrittenForThatRow()
    {
        var owner = await NewOwnerAsync();
        await SeedVaultAsync(owner, 3);
        Wraps.CurrentKeyId = NewKey;
        StorageRequests.Clear();
        var store = new HookedWrappedKeyStore(Services.GetRequiredService<IWrappedKeyStore>());
        var flipped = false;
        store.BeforeReplace = _ =>
        {
            if (!flipped)
            {
                flipped = true;
                Wraps.CurrentKeyId = OldKey;
            }

            return Task.CompletedTask;
        };

        var result = await BuildRewrapper(Wraps, wrappedKeys: store).RunOnceAsync(Token);

        Assert.Equal(DataKeyRewrapOutcome.Stopped, result.Outcome);
        Assert.Single(WritesTo(TableNames.Vaults));
        Assert.Equal(1, await CountKeyRowsOnAsync(owner.ObjectId, NewKey));
        Assert.Equal(3, await CountKeyRowsOnAsync(owner.ObjectId, OldKey));
        Assert.Equal(0, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
    }

    [Fact]
    public async Task KeyRewrap_RotationMidPass_RestartsForNewVersion()
    {
        var owner = await NewOwnerAsync();
        await SeedVaultAsync(owner, 3);
        Wraps.CurrentKeyId = NewKey;
        var store = new HookedWrappedKeyStore(Services.GetRequiredService<IWrappedKeyStore>());
        var rotated = false;
        store.BeforeReplace = _ =>
        {
            if (!rotated)
            {
                rotated = true;
                Wraps.CurrentKeyId = TwoVersionKeyWrapProvider.ThirdKeyId;
            }

            return Task.CompletedTask;
        };
        var stopped = await BuildRewrapper(Wraps, wrappedKeys: store).RunOnceAsync(Token);
        Assert.Equal(DataKeyRewrapOutcome.Stopped, stopped.Outcome);
        store.BeforeReplace = null;

        var restarted = await RunRewrapAsync();

        Assert.Equal(DataKeyRewrapOutcome.Finished, restarted.Outcome);
        Assert.Equal(4, await CountKeyRowsOnAsync(owner.ObjectId, TwoVersionKeyWrapProvider.ThirdKeyId));
        Assert.Equal(0, await CountKeyRowsOnAsync(owner.ObjectId, NewKey));
        var completed = await AuditRowsOfAsync(AuditEventType.DataKeyRewrapCompleted);
        Assert.Single(completed);
        Assert.Equal(TwoVersionKeyWrapProvider.ThirdKeyId, completed[0].GetString("TargetId"));
        Assert.Contains(NewKey, (await ReadLeaseAsync())?.Value.RetiredTargets ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task KeyRewrap_CompletedThenRotated_StartsNewPass()
    {
        var owner = await NewOwnerAsync();
        await SeedVaultAsync(owner, 3);
        Wraps.CurrentKeyId = NewKey;
        Assert.Equal(DataKeyRewrapOutcome.Finished, (await RunRewrapAsync()).Outcome);

        Wraps.CurrentKeyId = TwoVersionKeyWrapProvider.ThirdKeyId;
        var next = await RunRewrapAsync();

        Assert.Equal(DataKeyRewrapOutcome.Finished, next.Outcome);
        Assert.Equal(4, next.Rewrapped);
        Assert.Equal(4, await CountKeyRowsOnAsync(owner.ObjectId, TwoVersionKeyWrapProvider.ThirdKeyId));
        Assert.Equal(2, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
    }

    [Fact]
    public async Task KeyRewrap_OldVersionRowWrittenAfterCompletion_RecheckRewrapsIt()
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DateTimeOffset.UtcNow);
        var owner = await NewOwnerAsync();
        await SeedVaultAsync(owner, 2);
        Wraps.CurrentKeyId = NewKey;
        Assert.Equal(DataKeyRewrapOutcome.Finished, (await BuildRewrapperOnNewKey(time: clock).RunOnceAsync(Token)).Outcome);
        Wraps.CurrentKeyId = OldKey;
        var late = await NewSecretAsync(owner);
        Wraps.CurrentKeyId = NewKey;
        clock.Advance(TimeSpan.FromHours(25));

        var recheck = await BuildRewrapperOnNewKey(time: clock).RunOnceAsync(Token);

        Assert.Equal(DataKeyRewrapOutcome.Finished, recheck.Outcome);
        Assert.Equal(1, recheck.Rewrapped);
        Assert.Equal(NewKey, await DataKeyIdOfSecretAsync(owner.ObjectId, late.Id));
        Assert.Equal(2, await CountAuditAsync(AuditEventType.DataKeysRewrapped));
        Assert.Equal(2, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
    }

    [Fact]
    public async Task KeyRewrap_RecheckNothingStale_WritesNoAudit()
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DateTimeOffset.UtcNow);
        var owner = await NewOwnerAsync();
        await SeedVaultAsync(owner, 2);
        Wraps.CurrentKeyId = NewKey;
        Assert.Equal(DataKeyRewrapOutcome.Finished, (await BuildRewrapperOnNewKey(time: clock).RunOnceAsync(Token)).Outcome);
        var auditBefore = (await ListAuditRowsAsync()).Count;
        clock.Advance(TimeSpan.FromHours(25));

        var recheck = await BuildRewrapperOnNewKey(time: clock).RunOnceAsync(Token);

        Assert.Equal(DataKeyRewrapOutcome.Finished, recheck.Outcome);
        Assert.Equal(0, recheck.Rewrapped);
        Assert.Equal(auditBefore, (await ListAuditRowsAsync()).Count);
    }

    [Fact]
    public async Task KeyRewrap_TransferNotStarted_PartiesRewrappedAndPassCompletes()
    {
        var source = await NewOwnerAsync();
        var target = await NewOwnerAsync();
        await SeedVaultAsync(source, 2);
        await SeedVaultAsync(target, 2);
        await AddTransferAsync(source, target, started: false);
        Wraps.CurrentKeyId = NewKey;

        var result = await RunRewrapAsync();

        Assert.Equal(DataKeyRewrapOutcome.Finished, result.Outcome);
        Assert.Equal(0, result.SkippedOwners);
        Assert.Equal(3, await CountKeyRowsOnAsync(source.ObjectId, NewKey));
        Assert.Equal(3, await CountKeyRowsOnAsync(target.ObjectId, NewKey));
        Assert.Equal(1, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
    }

    [Fact]
    public async Task KeyRewrap_TransferStartsDuringPass_NotComplete()
    {
        var source = await NewOwnerAsync();
        var target = await NewOwnerAsync();
        await SeedVaultAsync(source, 2);
        await SeedVaultAsync(target, 2);
        var job = await AddTransferAsync(source, target, started: false);
        Wraps.CurrentKeyId = NewKey;
        var store = new HookedWrappedKeyStore(Services.GetRequiredService<IWrappedKeyStore>());
        var started = false;
        store.BeforeReplace = async _ =>
        {
            if (started)
            {
                return;
            }

            started = true;
            var current = await Services.GetRequiredService<ITransferJobStore>().GetAsync(job.Id, Token);
            current!.Value.StartedAt = DateTimeOffset.UtcNow;
            await Services.GetRequiredService<ITransferJobStore>().ReplaceAsync(current.Value, current.ETag, Token);
        };

        var result = await BuildRewrapper(Wraps, wrappedKeys: store).RunOnceAsync(Token);

        Assert.True(started);
        Assert.Equal(DataKeyRewrapOutcome.Finished, result.Outcome);
        Assert.Equal(0, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
        Assert.Null((await ReadLeaseAsync())?.Value.CompletedTarget);
    }

    [Fact]
    public async Task KeyRewrap_ActiveTransfer_SkipsBothPartiesAndNotComplete()
    {
        var source = await NewOwnerAsync();
        var target = await NewOwnerAsync();
        var bystander = await NewOwnerAsync();
        await SeedVaultAsync(source, 2);
        await SeedVaultAsync(target, 2);
        await SeedVaultAsync(bystander, 2);
        await AddTransferAsync(source, target, started: true);
        Wraps.CurrentKeyId = NewKey;

        var result = await RunRewrapAsync();

        Assert.Equal(DataKeyRewrapOutcome.Finished, result.Outcome);
        Assert.Equal(2, result.SkippedOwners);
        Assert.Equal(3, await CountKeyRowsOnAsync(bystander.ObjectId, NewKey));
        Assert.Equal(3, await CountKeyRowsOnAsync(source.ObjectId, OldKey));
        Assert.Equal(3, await CountKeyRowsOnAsync(target.ObjectId, OldKey));
        Assert.Equal(0, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
    }

    [Fact]
    public async Task KeyRewrap_AfterTransferPublishedWithOldVersion_NextPassRewraps()
    {
        var source = await NewOwnerAsync();
        var target = await NewOwnerAsync();
        await SeedVaultAsync(source, 2);
        await SeedVaultAsync(target, 2);
        var job = await AddTransferAsync(source, target, started: true);
        Wraps.CurrentKeyId = NewKey;
        Assert.Equal(0, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
        await RunRewrapAsync();

        var store = Services.GetRequiredService<ITransferJobStore>();
        var current = await store.GetAsync(job.Id, Token);
        current!.Value.State = TransferState.Completed;
        Assert.Equal(StoreWriteResult.Written, await store.CloseAsync(current.Value, current.ETag, Token));
        Wraps.CurrentKeyId = OldKey;
        await SeedVaultAsync(target, 1);
        Wraps.CurrentKeyId = NewKey;

        var next = await RunRewrapAsync();

        Assert.Equal(DataKeyRewrapOutcome.Finished, next.Outcome);
        Assert.Equal(0, next.SkippedOwners);
        Assert.Equal(1, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
        Assert.All(await AllKeyIdsAsync([source, target]), id => Assert.Equal(NewKey, id));
    }

    [Fact]
    public async Task KeyRewrap_LeaseHeldByOther_SkipsWithoutWrites()
    {
        var owner = await NewOwnerAsync();
        await SeedVaultAsync(owner, 2);
        Wraps.CurrentKeyId = NewKey;
        await Services.GetRequiredService<IMaintenanceLeaseStore>()
            .TryAcquireAsync(DataKeyRewrapper.LeaseName, "another-instance", TimeSpan.FromMinutes(2), Token);
        StorageRequests.Clear();

        var result = await RunRewrapAsync();

        Assert.Equal(DataKeyRewrapOutcome.Skipped, result.Outcome);
        Assert.Empty(AllWrites());
        Assert.Equal(OldKey, await DataKeyIdOfKeyRingAsync(owner.ObjectId));
    }

    [Fact]
    public async Task KeyRewrap_TwoRunnersConcurrently_EveryRowReadableOnce()
    {
        var first = await NewOwnerAsync();
        var second = await NewOwnerAsync();
        await SeedVaultAsync(first, 60);
        await SeedVaultAsync(second, 60);
        Wraps.CurrentKeyId = NewKey;
        StorageRequests.Clear();
        var runners = new[] { BuildRewrapperOnNewKey(), BuildRewrapperOnNewKey() };

        var results = await Task.WhenAll(runners.Select(runner => runner.RunOnceAsync(Token)));

        var expectedRows = 2 * 61;
        Assert.Equal(1, results.Count(result => result.Outcome == DataKeyRewrapOutcome.Finished));
        Assert.All(results.Where(result => result.Outcome != DataKeyRewrapOutcome.Finished), result =>
            Assert.Contains(result.Outcome, new[] { DataKeyRewrapOutcome.Skipped, DataKeyRewrapOutcome.Idle }));
        Assert.Equal(expectedRows, results.Sum(result => result.Rewrapped));
        Assert.Equal(expectedRows, WritesTo(TableNames.Vaults).Count);
        Assert.Equal(1, await CountAuditAsync(AuditEventType.DataKeyRewrapCompleted));
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task KeyRewrap_Queries_AllHavePartitionKey()
    {
        var source = await NewOwnerAsync();
        var target = await NewOwnerAsync();
        await SeedVaultAsync(source, 3);
        await SeedVaultAsync(target, 3);
        await AddTransferAsync(source, target, started: true);
        Wraps.CurrentKeyId = NewKey;
        StorageRequests.Clear();

        await RunRewrapAsync();

        Assert.NotEqual(0, StorageRequests.Count);
        Assert.Empty(StorageRequests.QueriesWithoutPartitionKey());
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task KeyRewrap_AllPaths_LogsAndAuditContainNoKeyBytes()
    {
        var owner = await NewOwnerAsync();
        var (secret, _) = await NewSecretWithMarkersAsync(owner);
        await SeedVaultAsync(owner, 2);
        await TamperWrappedKeyAsync(owner, VaultKeys.SecretRowKey(secret.Id, recycled: false));
        Wraps.CurrentKeyId = NewKey;
        await RunRewrapAsync();

        var throttled = await NewOwnerAsync();
        Wraps.CurrentKeyId = OldKey;
        await SeedVaultAsync(throttled, 3);
        Wraps.CurrentKeyId = NewKey;
        Wraps.ThrottleUnwrapsAfter(1);
        await RunRewrapAsync();
        Wraps.StopThrottling();
        await RunRewrapAsync();

        var forms = Wraps.IssuedMaterial.SelectMany(KeyMaterialForms).ToList();
        var logTexts = Logs.Entries.SelectMany(entry => new[] { entry.Message, entry.Exception ?? string.Empty }).ToList();
        var auditTexts = (await ListAuditRowsAsync()).SelectMany(row => row.Keys.Select(key => row[key]?.ToString() ?? string.Empty)).ToList();

        Assert.NotEmpty(Wraps.IssuedMaterial);
        Assert.NotEmpty(Logs.Entries);
        Assert.NotEmpty(auditTexts);
        Assert.DoesNotContain(logTexts, text => forms.Any(form => text.Contains(form, StringComparison.Ordinal)));
        Assert.DoesNotContain(auditTexts, text => forms.Any(form => text.Contains(form, StringComparison.Ordinal)));
    }

    private static IEnumerable<string> KeyMaterialForms(byte[] bytes) =>
    [
        Convert.ToBase64String(bytes),
        Convert.ToHexString(bytes),
        Convert.ToHexString(bytes).ToLowerInvariant(),
    ];

    private async Task<TransferJob> AddTransferAsync(TestUser source, TestUser target, bool started)
    {
        var now = DateTimeOffset.UtcNow;
        var job = new TransferJob
        {
            Id = Guid.NewGuid(),
            State = TransferState.Approved,
            ScopeKind = TransferScopeKind.AllItems,
            Category = ReasonCategory.RoleChange,
            SourceUserId = source.ObjectId,
            TargetUserId = target.ObjectId,
            Reason = "Role change, the vault moves to the new owner",
            RequestedBy = source.ObjectId,
            RequestedAt = now,
            ExpiresAt = now.AddDays(1),
            StartedAt = started ? now : null,
        };
        Assert.Equal(StoreWriteResult.Written, await Services.GetRequiredService<ITransferJobStore>().AddWithMarkerAsync(job, Token));
        return job;
    }

    private async Task TamperWrappedKeyAsync(TestUser owner, string rowKey)
    {
        var row = await ReadVaultRowAsync(owner.ObjectId, rowKey);
        var bytes = row.GetBinary(WrappedKeyColumn)
            ?? throw new InvalidOperationException("The row has no wrapped key.");
        bytes[^1] ^= 0x01;
        await VaultsTable.UpdateEntityAsync(
            new TableEntity(row.PartitionKey, row.RowKey) { [WrappedKeyColumn] = bytes },
            ETag.All,
            TableUpdateMode.Merge,
            Token);
    }
}
