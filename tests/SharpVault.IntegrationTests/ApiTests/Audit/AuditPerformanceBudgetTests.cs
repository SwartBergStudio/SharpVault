// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Diagnostics;
using SharpVault.Domain.Audit;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.ApiTests.Sharing;
using SharpVault.Infrastructure.Storage;

namespace SharpVault.IntegrationTests.ApiTests.Audit;

[Collection(nameof(PerformanceTestGroup))]
[Trait("Category", "Performance")]
public sealed class AuditPerformanceBudgetTests(ApiTestFactory factory) : SharingFunctionalTestBase(factory)
{
    private const int SearchRows = 3000;
    private const int ScanRows = 5000;
    private const int ExportRows = 5000;
    private const int SecretActivityRows = 60;
    private const int PageSize = 50;
    private const int NameChunkSize = 14;
    private const int SearchStorageCallBudget = 4;
    private const int ExportStorageCallBudget = 25;
    private const int ExportUserPageBudget = 50;
    private const string ExportWrite = "POST";

    private static readonly DateOnly From = new(2023, 2, 1);
    private static readonly DateOnly To = new(2023, 2, 28);
    private static readonly DateTimeOffset MonthStart = new(2023, 2, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan SearchBudget = TimeSpan.FromMilliseconds(750);
    private static readonly TimeSpan SecretActivityBudget = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan ExportBudget = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task AuditSearch_PageOf50In3000Rows_UnderBudgetWithinCallBounds()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await AuditApi.AppendAsync(Factory, SeedRows(SearchRows, AuditEventType.SecretCreated), cancellationToken);
        using var client = ClientFor(TestUsers.Admin);
        var query = AuditApi.Query(From, To, pageSize: PageSize);
        await AuditApi.SearchPageAsync(client, query, cancellationToken);
        StorageRequests.Clear();

        var stopwatch = Stopwatch.StartNew();
        var page = await AuditApi.SearchPageAsync(client, query, cancellationToken);
        stopwatch.Stop();

        Assert.Equal(PageSize, page.Items.Count);
        Assert.True(stopwatch.Elapsed < SearchBudget, $"Search page took {stopwatch.ElapsedMilliseconds} ms, budget {SearchBudget.TotalMilliseconds} ms.");
        Assert.True(AuditApi.QueryCount(StorageRequests.Requests, TableNames.AuditLog) <= SearchStorageCallBudget);
        Assert.True(AuditApi.QueryCount(StorageRequests.Requests, TableNames.Users) <= NameQueryBudget(page.Items.Select(item => item.ActorId)));
        AssertNoQueryWithoutPartitionKey();
    }

    [Fact]
    public async Task AuditSearch_NothingMatches_UnderBudgetAndReturnsCursor()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await AuditApi.AppendAsync(Factory, SeedAcrossMonths(ScanRows, AuditEventType.SecretCreated), cancellationToken);
        using var client = ClientFor(TestUsers.Admin);
        var query = AuditApi.Query(AuditApi.WindowStart, AuditApi.WindowEnd, eventTypes: nameof(AuditEventType.UserLocked), pageSize: PageSize);
        await AuditApi.SearchPageAsync(client, query, cancellationToken);
        StorageRequests.Clear();

        var stopwatch = Stopwatch.StartNew();
        var page = await AuditApi.SearchPageAsync(client, query, cancellationToken);
        stopwatch.Stop();

        Assert.Empty(page.Items);
        Assert.NotNull(page.ContinuationToken);
        Assert.True(stopwatch.Elapsed < SearchBudget, $"Empty search took {stopwatch.ElapsedMilliseconds} ms, budget {SearchBudget.TotalMilliseconds} ms.");
        Assert.Equal(SearchStorageCallBudget, AuditApi.QueryCount(StorageRequests.Requests, TableNames.AuditLog));
        AssertNoQueryWithoutPartitionKey();
    }

    [Fact]
    public async Task SecretActivity_PageOf50_UnderBudgetWithOnePointReadOneQueryAndNameChunks()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var secret = await NewSecretAsync();
        await AuditApi.AppendAsync(Factory, SeedSecretRows(secret.Id, SecretActivityRows), cancellationToken);
        using var client = ClientFor(Owner);
        var query = AuditApi.ActivityQuery(pageSize: PageSize);
        await AuditApi.SecretActivityPageAsync(client, secret.Id, query, cancellationToken);
        StorageRequests.Clear();

        var stopwatch = Stopwatch.StartNew();
        var page = await AuditApi.SecretActivityPageAsync(client, secret.Id, query, cancellationToken);
        stopwatch.Stop();

        Assert.Equal(PageSize, page.Items.Count);
        Assert.NotNull(page.ContinuationToken);
        Assert.True(stopwatch.Elapsed < SecretActivityBudget, $"Secret activity page took {stopwatch.ElapsedMilliseconds} ms, budget {SecretActivityBudget.TotalMilliseconds} ms.");
        Assert.Equal(1, AuditApi.QueryCount(StorageRequests.Requests, TableNames.SecretAuditLog));
        Assert.True(AuditApi.QueryCount(StorageRequests.Requests, TableNames.Users) <= NameQueryBudget(page.Items.Select(item => item.ActorId)));
        AssertNoQueryWithoutPartitionKey();
    }

    [Fact]
    public async Task AuditExport_5000Rows_UnderFiveSecondsWithinCallBudget()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await AuditApi.AppendAsync(Factory, SeedRows(ExportRows, AuditEventType.SecretCreated), cancellationToken);
        using var client = ClientFor(TestUsers.Admin);
        await client.GetAsync(MePath, cancellationToken);
        StorageRequests.Clear();

        var stopwatch = Stopwatch.StartNew();
        var export = await AuditApi.ExportDtoAsync(client, AuditApi.Query(From, To), cancellationToken);
        stopwatch.Stop();

        Assert.True(export.RowCount > 0);
        Assert.True(stopwatch.Elapsed < ExportBudget, $"Export took {stopwatch.ElapsedMilliseconds} ms, budget {ExportBudget.TotalMilliseconds} ms.");
        var auditWrites = StorageRequests.Requests.Where(request => request.Method == ExportWrite && request.Path.Contains("/" + TableNames.AuditLog, StringComparison.Ordinal)).Select(request => request.Path + " " + request.Filter).ToList();
        Assert.True(auditWrites.Count == 1, string.Join(" | ", auditWrites));
        Assert.True(AuditApi.QueryCount(StorageRequests.Requests, TableNames.AuditLog) <= ExportStorageCallBudget);
        Assert.True(AuditApi.QueryCount(StorageRequests.Requests, TableNames.Users) <= ExportUserPageBudget);
        AssertNoQueryWithoutPartitionKey();
    }

    private static IEnumerable<AuditEntry> SeedRows(int count, AuditEventType eventType) =>
        Enumerable.Range(0, count).Select(index => AuditApi.Entry(eventType, MonthStart.AddSeconds(index), Guid.NewGuid()));

    private static IEnumerable<AuditEntry> SeedAcrossMonths(int count, AuditEventType eventType) =>
        Enumerable.Range(0, count).Select(index => AuditApi.Entry(eventType, new DateTimeOffset(2023, 1 + (index % 4), 15, 0, 0, 0, TimeSpan.Zero).AddSeconds(index), Guid.NewGuid()));

    private static IEnumerable<AuditEntry> SeedSecretRows(Guid secretId, int count) =>
        Enumerable.Range(0, count).Select(index =>
        {
            var entry = AuditApi.Entry(AuditEventType.SecretValueRevealed, MonthStart.AddSeconds(index), Guid.NewGuid());
            entry.OwnerId = TestUsers.User.ObjectId;
            entry.SecretId = secretId;
            return entry;
        });

    private static int NameQueryBudget(IEnumerable<Guid> actors) =>
        (actors.Distinct().Count() + NameChunkSize - 1) / NameChunkSize;
}
