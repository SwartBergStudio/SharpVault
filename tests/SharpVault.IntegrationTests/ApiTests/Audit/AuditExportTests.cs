// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Domain.Audit;
using SharpVault.Dtos.Sharing;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.ApiTests.Sharing;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Support;
using SharpVault.IntegrationTests.Vault;

namespace SharpVault.IntegrationTests.ApiTests.Audit;

[Collection(nameof(StorageTestGroup))]
public sealed class AuditExportTests(ApiTestFactory factory) : SharingFunctionalTestBase(factory)
{
    private const int RowCap = 5000;
    private const int ExportCallBudget = 25;
    private const int UserPageBudget = 50;
    private const int ExportsPerMinute = 2;
    private const string CsvHeaderStart = "OccurredAtUtc";

    [Fact]
    [Trait("Category", "Security")]
    public async Task AuditExport_AfterCreateRevealShare_CsvContainsNoNameOrValue()
    {
        await WarmUpAsync(Owner);
        await WarmUpAsync(TestUsers.OtherUser);
        var markers = new PlaintextMarkers();
        var secret = await NewSecretAsync(markers);
        await OwnerRevealValueAsync(secret.Id);
        await ShareSecretAsync(secret.Id, TestUsers.OtherUser, SharePermissionDto.View);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await using var host = AuditApi.WithRaisedExportLimit(Factory);
        using var admin = CreateClientFor(host, TestTokens.Create(TestUsers.Admin));

        var export = await AuditApi.ExportDtoAsync(admin, AuditApi.Query(today.AddDays(-6), today), Token);

        Assert.NotEmpty(export.Csv);
        foreach (var marker in new[] { markers.Name, markers.Username, markers.Url, markers.Tag, markers.Value, markers.Notes })
        {
            Assert.DoesNotContain(marker, export.Csv, StringComparison.Ordinal);
        }
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task AuditExport_Success_WritesAuditLogExportedWithFilter()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var from = today.AddDays(-6);
        var filterUser = TestUsers.OtherUser.ObjectId.ToString("D", CultureInfo.InvariantCulture);
        await using var host = AuditApi.WithRaisedExportLimit(Factory);
        using var admin = CreateClientFor(host, TestTokens.Create(TestUsers.Admin));

        using var response = await AuditApi.ExportAsync(
            admin,
            AuditApi.Query(from, today, userId: filterUser, eventTypes: nameof(AuditEventType.UserLocked)),
            Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var row = Assert.Single(await VaultAuditRowsAsync(AuditEventType.AuditLogExported));
        var reason = row.GetString("Reason");
        Assert.NotNull(reason);
        Assert.Contains($"from={AuditApi.Day(from)};", reason, StringComparison.Ordinal);
        Assert.Contains($"to={AuditApi.Day(today)};", reason, StringComparison.Ordinal);
        Assert.Contains($"user={filterUser}", reason, StringComparison.Ordinal);
        Assert.Equal(filterUser, row.GetString("TargetId"));
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task AuditExport_AuditWriteFails_Returns500WithoutCsv()
    {
        await using var host = Factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IAuditLog, ThrowingAuditLog>()));
        using var client = CreateClientFor(host, TestTokens.Create(TestUsers.Admin));
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        StorageRequests.Clear();

        using var response = await AuditApi.ExportAsync(client, AuditApi.Query(today.AddDays(-6), today), Token);
        var body = await response.Content.ReadAsStringAsync(Token);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain(CsvHeaderStart, body, StringComparison.Ordinal);
        Assert.Equal(0, AuditApi.QueryCount(StorageRequests.Requests, TableNames.AuditLog));
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task AuditExport_OverRateLimit_Returns429()
    {
        await WarmUpAsync(TestUsers.Admin);
        await using var host = Factory.WithWebHostBuilder(builder =>
            builder.UseSetting("VaultRateLimits:AuditExportsPerMinute", ExportsPerMinute.ToString(CultureInfo.InvariantCulture)));
        using var client = CreateClientFor(host, TestTokens.Create(TestUsers.Admin));
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var query = AuditApi.Query(today.AddDays(-6), today);

        for (var call = 0; call < ExportsPerMinute; call++)
        {
            using var allowed = await AuditApi.ExportAsync(client, query, Token);
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        using var limited = await AuditApi.ExportAsync(client, query, Token);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task AuditExport_OverRowCap_TruncatesAndSignals()
    {
        await SeedTodayAsync(RowCap + 1);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await using var host = AuditApi.WithRaisedExportLimit(Factory);
        using var admin = CreateClientFor(host, TestTokens.Create(TestUsers.Admin));

        var export = await AuditApi.ExportDtoAsync(admin, AuditApi.Query(today, today), Token);

        Assert.Equal(RowCap, export.RowCount);
        Assert.True(export.IsTruncated);
        Assert.NotNull(export.CompleteFrom);
    }

    [Fact]
    [Trait("Category", "Performance")]
    public async Task AuditExport_5000Rows_StaysWithinCallBudget()
    {
        await SeedTodayAsync(RowCap + 1);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await using var host = AuditApi.WithRaisedExportLimit(Factory);
        using var admin = CreateClientFor(host, TestTokens.Create(TestUsers.Admin));
        await admin.GetAsync(MePath, Token);
        StorageRequests.Clear();

        var export = await AuditApi.ExportDtoAsync(admin, AuditApi.Query(today, today), Token);

        Assert.Equal(RowCap, export.RowCount);
        Assert.InRange(AuditApi.QueryCount(StorageRequests.Requests, TableNames.AuditLog), 1, ExportCallBudget);
        Assert.InRange(AuditApi.QueryCount(StorageRequests.Requests, TableNames.Users), 1, UserPageBudget);
        Assert.Equal(1, StorageRequests.Requests.Count(request => request.Method == "POST" && request.Path.Contains("/" + TableNames.AuditLog, StringComparison.Ordinal)));
        AssertNoQueryWithoutPartitionKey();
    }

    private async Task SeedTodayAsync(int count)
    {
        var midnight = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero);
        var entries = Enumerable.Range(0, count)
            .Select(index => AuditApi.Entry(AuditEventType.SecretCreated, midnight.AddSeconds(index)))
            .ToList();
        await AuditApi.AppendAsync(Factory, entries, Token);
    }
}
