// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Diagnostics;
using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using SharpVault.Dtos.Settings;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;

namespace SharpVault.IntegrationTests.ApiTests.Settings;

[Collection(nameof(PerformanceTestGroup))]
[Trait("Category", "Performance")]
public sealed class AdminSettingsPerformanceTests(ApiTestFactory factory) : ApiSecurityTestBase(factory)
{
    private const int CachedRequests = 100;
    private const int GetStorageCallBudget = 2;
    private const int PutReadBudget = 2;
    private const int PutWriteBudget = 2;
    private const int FirstIdleSeconds = 600;
    private const int SecondIdleSeconds = 660;
    private const int ThirdIdleSeconds = 720;
    private const string AccessCacheTtl = "00:00:30";
    private const string SettingsTable = "/Settings(";
    private const string AuditTable = "/AuditLog";
    private static readonly TimeSpan GetBudget = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan PutBudget = TimeSpan.FromMilliseconds(300);

    [Fact]
    public async Task AdminSettingsGet_UnderBudgetWithPointReads()
    {
        var ct = TestContext.Current.CancellationToken;
        using var host = CreateHostWithAccessCache();
        using var admin = CreateClientFor(host, TestTokens.Create(TestUsers.Admin));
        await AdminSettingsApi.GetAsync(admin, ct);
        StorageRequests.Clear();

        var stopwatch = Stopwatch.StartNew();
        using var response = await AdminSettingsApi.GetAsync(admin, ct);
        stopwatch.Stop();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(stopwatch.Elapsed < GetBudget, $"GET settings took {stopwatch.ElapsedMilliseconds} ms, budget {GetBudget.TotalMilliseconds} ms.");
        Assert.True(StorageRequests.Count <= GetStorageCallBudget, $"GET settings made {StorageRequests.Count} storage calls: {string.Join(" | ", StorageRequests.Requests.Select(request => request.Method + " " + request.Path))}");
        Assert.Equal(1, StorageRequests.Requests.Count(request => request.Path.Contains(SettingsTable, StringComparison.Ordinal)));
        AssertNoQueryWithoutPartitionKey();
    }

    [Fact]
    public async Task AdminSettingsPut_UnderBudgetWithOneWriteAndOneAudit()
    {
        var ct = TestContext.Current.CancellationToken;
        using var host = CreateHostWithAccessCache();
        using var admin = CreateClientFor(host, TestTokens.Create(TestUsers.Admin));
        var current = await AdminSettingsApi.ReadAsync(admin, ct);
        var created = await AdminSettingsApi.SaveAsync(admin, WithIdle(AdminSettingsApi.BodyFrom(current), FirstIdleSeconds), current.ConcurrencyToken, ct);
        var replaced = await AdminSettingsApi.SaveAsync(admin, WithIdle(AdminSettingsApi.BodyFrom(current), SecondIdleSeconds), created.ConcurrencyToken, ct);
        StorageRequests.Clear();

        var stopwatch = Stopwatch.StartNew();
        using var response = await AdminSettingsApi.PutAsync(admin, WithIdle(AdminSettingsApi.BodyFrom(current), ThirdIdleSeconds), replaced.ConcurrencyToken, ct);
        stopwatch.Stop();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(stopwatch.Elapsed < PutBudget, $"PUT settings took {stopwatch.ElapsedMilliseconds} ms, budget {PutBudget.TotalMilliseconds} ms.");
        Assert.True(StorageRequests.Requests.Count(request => request.Method == "GET") <= PutReadBudget);
        Assert.Equal(PutWriteBudget, WriteRequests().Count);
        Assert.Equal(1, WriteRequests().Count(request => request.Path.Contains(AuditTable, StringComparison.Ordinal)));
        AssertNoQueryWithoutPartitionKey();
    }

    [Fact]
    public async Task AccessCheck_100Requests_AtMostOneSettingsRead()
    {
        var ct = TestContext.Current.CancellationToken;
        using var allowing = Factory.WithWebHostBuilder(builder => builder.UseSetting("Tenancy:AllowGuests", "true"));
        using var guest = CreateClientFor(allowing, TestTokens.Create(TestUsers.Guest));
        using (var warm = await guest.GetAsync(MePath, ct))
        {
            Assert.Equal(HttpStatusCode.OK, warm.StatusCode);
        }

        StorageRequests.Clear();
        for (var call = 0; call < CachedRequests; call++)
        {
            using var response = await guest.GetAsync(MePath, ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.True(StorageRequests.Requests.Count(request => request.Path.Contains(SettingsTable, StringComparison.Ordinal)) <= 1);
        AssertNoQueryWithoutPartitionKey();
    }

    private WebApplicationFactory<Program> CreateHostWithAccessCache() =>
        Factory.WithWebHostBuilder(builder => builder.UseSetting("UserAccess:CacheTtl", AccessCacheTtl));

    private static UpdateOrganisationSettingsRequestDto WithIdle(UpdateOrganisationSettingsRequestDto body, int idleSeconds)
    {
        body.IdleLockTimeoutSeconds = idleSeconds;
        return body;
    }
}
