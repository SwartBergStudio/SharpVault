// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Diagnostics;
using System.Globalization;
using System.Net;
using Azure.Data.Tables;
using Microsoft.Extensions.DependencyInjection;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Infrastructure.Storage;
using SharpVault.Infrastructure.Vaults;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Storage;
using SharpVault.IntegrationTests.Vault;

namespace SharpVault.IntegrationTests.ApiTests.Vault;

[Collection(nameof(PerformanceTestGroup))]
[Trait("Category", "Performance")]
public sealed class RevealLimitPerformanceTests(ApiTestFactory factory) : VaultSecurityTestBase(factory)
{
    private const int Samples = 40;
    private const int UnlimitedPerMinute = 100_000;
    private const double P95BudgetMilliseconds = 100;
    private const double P95Fraction = 0.95;
    private const int CountersPerReveal = 2;
    private const int RowsToPurge = 150;
    private const int BatchSize = VaultStorageLimits.MaxActionsPerTransaction;
    private const int PurgeQueries = 7;
    private const string BatchMarker = "batch";
    private const string CountColumn = "Count";

    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public async Task Reveal_SharedLimit_AddsTwoCallsAndP95Under100ms()
    {
        var api = ApiFor(TestUsers.User);
        var secret = await CreateSecretAsync(api, new PlaintextMarkers());
        var store = Factory.Services.GetRequiredService<IRevealQuotaStore>();

        for (var reveal = 0; reveal < Samples; reveal++)
        {
            StorageRequests.Clear();
            Assert.Equal(HttpStatusCode.OK, (await api.RevealSecretAsync(secret.Id, ViewValue)).Response.StatusCode);
            var counters = StorageRequests.Requests.Where(request => request.Path.Contains(TableNames.RevealCounters, StringComparison.Ordinal)).ToList();
            Assert.Equal(CountersPerReveal, counters.Count);
            Assert.Equal(1, counters.Count(request => request.Method == "GET"));
        }

        var timings = new List<double>(Samples);
        for (var call = 0; call < Samples; call++)
        {
            var started = Stopwatch.GetTimestamp();
            await store.TryConsumeAsync(TestUsers.User.ObjectId, DateTimeOffset.UtcNow, UnlimitedPerMinute, Token);
            timings.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }

        var p95 = Percentile(timings, P95Fraction);
        TestContext.Current.SendDiagnosticMessage("Reveal counter p95 over {0} calls: {1:F2} ms", Samples, p95);
        Assert.True(p95 <= P95BudgetMilliseconds, $"The counter p95 was {p95:F2} ms.");
    }

    [Fact]
    public async Task Purge_CounterRun_UsesSevenQueriesAndOneBatchPerHundredRows()
    {
        await SeedCounterRowsAsync(Now.AddDays(-1), RowsToPurge);
        var store = Factory.Services.GetRequiredService<IRevealQuotaStore>();
        StorageRequests.Clear();

        var removed = await store.PurgeExpiredAsync(Now, Token);

        var queries = StorageRequests.Requests.Where(request => request.IsEntityQuery).ToList();
        var batches = StorageRequests.Requests.Count(request => request.Method == "POST" && request.Path.Contains(BatchMarker, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(RowsToPurge, removed);
        Assert.Equal(PurgeQueries, queries.Count);
        Assert.Equal((int)Math.Ceiling(RowsToPurge / (double)BatchSize), batches);
        Assert.Empty(StorageRequests.QueriesWithoutPartitionKey());
    }

    private async Task SeedCounterRowsAsync(DateTimeOffset day, int rows)
    {
        var table = GetTableClient(TableNames.RevealCounters);
        var partition = day.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var entities = Enumerable.Range(0, rows)
            .Select(_ => new TableEntity(partition, $"{Guid.NewGuid():N}_0000") { [CountColumn] = 1 })
            .ToList();
        foreach (var chunk in entities.Chunk(BatchSize))
        {
            await table.SubmitTransactionAsync(chunk.Select(entity => new TableTransactionAction(TableTransactionActionType.Add, entity)), Token);
        }
    }

    private static double Percentile(IReadOnlyList<double> values, double fraction)
    {
        var ordered = values.OrderBy(value => value).ToList();
        var index = (int)Math.Ceiling(fraction * ordered.Count) - 1;
        return ordered[Math.Max(index, 0)];
    }
}
