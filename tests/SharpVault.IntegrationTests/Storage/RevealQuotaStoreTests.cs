// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Net.Http;
using Azure.Core;
using Azure.Core.Pipeline;
using Azure.Data.Tables;
using SharpVault.Infrastructure.RateLimiting;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.ApiTests;
using SharpVault.IntegrationTests.Factories;

namespace SharpVault.IntegrationTests.Storage;

[Collection(nameof(StorageTestGroup))]
public sealed class RevealQuotaStoreTests(ApiTestFactory factory) : BaseIntegrationTest(factory)
{
    private const int UnlimitedPerMinute = 100_000;
    private const int MaxAttempts = 8;
    private const string CountColumn = "Count";
    private const string DayFormat = "yyyyMMdd";
    private const int PurgeWindowDays = 7;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly DateTimeOffset Now = new(2026, 12, 28, 12, 30, 20, TimeSpan.Zero);

    private static readonly Guid User = Guid.Parse("3f1c2a4e-5b6d-4e7f-8a9b-0c1d2e3f4a5b");

    [Fact]
    [Trait("Category", "Security")]
    public async Task TryConsume_ConflictOnEveryAttempt_RejectsAfterEightAttempts()
    {
        using var transport = new StaleEtagTransport();
        var store = StoreWith(transport);
        await store.TryConsumeAsync(User, Now, UnlimitedPerMinute, Token);
        transport.Arm();

        var decision = await store.TryConsumeAsync(User, Now, UnlimitedPerMinute, Token);

        Assert.False(decision.Allowed);
        Assert.Equal(MaxAttempts, transport.Updates);
        Assert.Equal(1, await StoredCountAsync(User, Now));
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task TryConsume_LostReplyOnUpdate_OverCountsByAtMostOne()
    {
        using var transport = new LostReplyTransport();
        var store = StoreWith(transport);
        var allowed = 0;
        if ((await store.TryConsumeAsync(User, Now, UnlimitedPerMinute, Token)).Allowed)
        {
            allowed++;
        }

        transport.LoseNextReply(RequestMethod.Put);
        try
        {
            if ((await store.TryConsumeAsync(User, Now, UnlimitedPerMinute, Token)).Allowed)
            {
                allowed++;
            }
        }
        catch (Exception exception) when (exception is IOException or Azure.RequestFailedException or HttpRequestException)
        {
        }

        Assert.True(transport.Fired);
        var overCount = await StoredCountAsync(User, Now) - allowed;
        Assert.InRange(overCount, 0, 1);
    }

    [Fact]
    public async Task Purge_CounterPartitionsOneToSevenDaysOld_AreDeleted_TodayIsKept()
    {
        var table = GetTableClient(TableNames.RevealCounters);
        for (var daysBack = 0; daysBack <= PurgeWindowDays + 1; daysBack++)
        {
            await table.AddEntityAsync(CounterRow(Now.AddDays(-daysBack), Guid.NewGuid()), Token);
        }

        var removed = await new TableRevealQuotaStore(Factory.StorageAdminClient).PurgeExpiredAsync(Now, Token);

        Assert.Equal(PurgeWindowDays, removed);
        Assert.Equal(1, await CountPartitionAsync(table, Now));
        Assert.Equal(0, await CountPartitionAsync(table, Now.AddDays(-1)));
        Assert.Equal(0, await CountPartitionAsync(table, Now.AddDays(-PurgeWindowDays)));
        Assert.Equal(1, await CountPartitionAsync(table, Now.AddDays(-PurgeWindowDays - 1)));
    }

    private TableRevealQuotaStore StoreWith(HttpPipelineTransport transport) =>
        new(new TableServiceClient(Factory.AzuriteConnectionString, new TableClientOptions { Transport = transport }));

    private async Task<int> StoredCountAsync(Guid userId, DateTimeOffset now)
    {
        var rowKey = $"{userId.ToString("N", CultureInfo.InvariantCulture)}_{now.ToUniversalTime().ToString("HHmm", CultureInfo.InvariantCulture)}";
        var row = await GetTableClient(TableNames.RevealCounters).GetEntityIfExistsAsync<TableEntity>(now.ToString(DayFormat, CultureInfo.InvariantCulture), rowKey, cancellationToken: Token);
        return row.Value?.GetInt32(CountColumn) ?? 0;
    }

    private static TableEntity CounterRow(DateTimeOffset day, Guid userId) =>
        new(day.ToString(DayFormat, CultureInfo.InvariantCulture), $"{userId:N}_0000") { [CountColumn] = 1 };

    private static async Task<int> CountPartitionAsync(TableClient table, DateTimeOffset day)
    {
        var count = 0;
        await foreach (var _ in table.QueryAsync<TableEntity>(filter: TableClient.CreateQueryFilter($"PartitionKey eq {day.ToString(DayFormat, CultureInfo.InvariantCulture)}"), select: ["RowKey"], cancellationToken: TestContext.Current.CancellationToken))
        {
            count++;
        }

        return count;
    }
}
