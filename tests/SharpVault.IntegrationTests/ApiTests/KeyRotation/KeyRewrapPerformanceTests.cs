// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Diagnostics;
using SharpVault.Application.Features.KeyRotation;
using SharpVault.Domain.Audit;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Storage;

namespace SharpVault.IntegrationTests.ApiTests.KeyRotation;

[Collection(nameof(KeyRewrapTestGroup))]
[Trait("Category", "Performance")]
public sealed class KeyRewrapPerformanceTests(KeyRewrapTestFactory factory) : KeyRewrapTestBase(factory)
{
    private const int OwnerCount = 100;
    private const int IdleBudgetMilliseconds = 50;
    private const int NothingStaleBudgetMilliseconds = 2000;
    private const int HundredRowsBudgetMilliseconds = 3000;
    private const int StaleSecretsWithinOnePage = 98;

    [Fact]
    public async Task KeyRewrap_IdleTick_WithinBudgetAndCalls()
    {
        var owner = await NewOwnerAsync();
        await SeedVaultAsync(owner, 4);
        Wraps.CurrentKeyId = NewKey;
        Assert.Equal(DataKeyRewrapOutcome.Finished, (await RunRewrapAsync()).Outcome);
        await RunRewrapAsync();
        StorageRequests.Clear();
        Wraps.Clear();

        var started = Stopwatch.GetTimestamp();
        var result = await RunRewrapAsync();
        var elapsed = Stopwatch.GetElapsedTime(started);

        Assert.Equal(DataKeyRewrapOutcome.Idle, result.Outcome);
        Assert.True(elapsed.TotalMilliseconds < IdleBudgetMilliseconds, $"The idle tick took {elapsed.TotalMilliseconds:F1} ms.");
        Assert.Single(StorageRequests.Requests);
        Assert.Equal("GET", StorageRequests.Requests[0].Method);
        Assert.Null(StorageRequests.Requests[0].Filter);
        Assert.Contains(TableNames.Maintenance, StorageRequests.Requests[0].Path, StringComparison.Ordinal);
        Assert.Equal(1, Wraps.Wraps);
    }

    [Fact]
    public async Task KeyRewrap_NothingStalePass_WithinBudgetAndCalls()
    {
        for (var index = 0; index < OwnerCount; index++)
        {
            await NewOwnerAsync();
        }

        Wraps.CurrentKeyId = NewKey;
        StorageRequests.Clear();

        var started = Stopwatch.GetTimestamp();
        var result = await RunRewrapAsync();
        var elapsed = Stopwatch.GetElapsedTime(started);

        Assert.Equal(DataKeyRewrapOutcome.Finished, result.Outcome);
        Assert.True(elapsed.TotalMilliseconds < NothingStaleBudgetMilliseconds, $"The pass took {elapsed.TotalMilliseconds:F1} ms.");
        Assert.Equal(OwnerCount, StorageRequests.Requests.Count(request => request.IsEntityQuery && request.Path.Contains(TableNames.Vaults, StringComparison.Ordinal)));
        Assert.Equal(1, StorageRequests.Requests.Count(request => request.IsEntityQuery && request.Path.Contains(TableNames.Users, StringComparison.Ordinal)));
        Assert.Equal(2, StorageRequests.Requests.Count(request => request.IsEntityQuery && request.Path.Contains(TableNames.TransferJobs, StringComparison.Ordinal)));
        Assert.Equal(4, WritesTo(TableNames.Maintenance).Count);
        Assert.Single(WritesTo(TableNames.AuditLog));
        Assert.Empty(StorageRequests.QueriesWithoutPartitionKey());
    }

    [Fact]
    public async Task KeyRewrap_HundredRows_WithinBudgetAndCalls()
    {
        var owner = await NewOwnerAsync();
        await SeedVaultAsync(owner, StaleSecretsWithinOnePage);
        Wraps.CurrentKeyId = NewKey;
        StorageRequests.Clear();
        Wraps.Clear();

        var started = Stopwatch.GetTimestamp();
        var result = await RunRewrapAsync();
        var elapsed = Stopwatch.GetElapsedTime(started);

        Assert.Equal(DataKeyRewrapOutcome.Finished, result.Outcome);
        Assert.Equal(StaleSecretsWithinOnePage + 1, result.Rewrapped);
        Assert.True(elapsed.TotalMilliseconds < HundredRowsBudgetMilliseconds, $"The rewrap took {elapsed.TotalMilliseconds:F1} ms.");
        Assert.Equal(1, StorageRequests.Requests.Count(request => request.IsEntityQuery && request.Path.Contains(TableNames.Vaults, StringComparison.Ordinal)));
        Assert.Equal(StaleSecretsWithinOnePage + 1, WritesTo(TableNames.Vaults).Count);
        Assert.Equal(2, WritesTo(TableNames.AuditLog).Count(write => write.Method == "POST"));
        Assert.Equal(StaleSecretsWithinOnePage + 1, Wraps.Unwraps);
        Assert.Equal(StaleSecretsWithinOnePage + 2, Wraps.Wraps);
    }
}
