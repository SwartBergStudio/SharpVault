// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

extern alias WebApp;

using System.Diagnostics;
using Microsoft.AspNetCore.Mvc.Testing;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Storage;
using SharpVault.IntegrationTests.WebTests;

namespace SharpVault.IntegrationTests.DataProtection;

[Collection(nameof(WebApiTestGroup))]
[Trait("Category", "Performance")]
public sealed class DataProtectionPerformanceTests(ApiTestFactory api, WebTestFactory web)
{
    private const int RequestCount = 20;
    private const string SignInPath = "/account/sign-in";
    private const int StartupBudgetMilliseconds = 1000;
    private const int ExpectedStartupQueries = 2;
    private const int ExpectedStartupInserts = 1;

    [Fact]
    public async Task WebRequests_AfterStartup_NoDataProtectionStorageCalls()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await api.ResetStorageAsync(cancellationToken);
        var recorder = new StorageRequestRecorder();
        using var host = web.WithDataProtectionTable(DataProtectionTestHosts.TableFor(api, recorder));
        using var client = CreateClient(host);
        recorder.Clear();

        for (var index = 0; index < RequestCount; index++)
        {
            using var response = await client.GetAsync(SignInPath, cancellationToken);
            WebTestSupport.AssertTenantAuthorizeRedirect(response);
        }

        Assert.Equal(0, recorder.Count);
    }

    [Fact]
    public async Task WebStartup_EmptyTable_WithinBudgetAndCalls()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await api.ResetStorageAsync(cancellationToken);
        var recorder = new StorageRequestRecorder();
        using var host = web.WithDataProtectionTable(DataProtectionTestHosts.TableFor(api, recorder));

        var stopwatch = Stopwatch.StartNew();
        using var client = CreateClient(host);
        stopwatch.Stop();

        Assert.True(stopwatch.ElapsedMilliseconds < StartupBudgetMilliseconds, $"Startup took {stopwatch.ElapsedMilliseconds} ms.");
        Assert.Equal(ExpectedStartupQueries, recorder.Requests.Count(request => request.IsEntityQuery));
        Assert.Equal(ExpectedStartupInserts, recorder.Requests.Count(request => request.Method == HttpMethod.Post.Method));
        Assert.Equal(ExpectedStartupQueries + ExpectedStartupInserts, recorder.Count);
    }

    private static HttpClient CreateClient(WebApplicationFactory<WebApp::Program> host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });
}
