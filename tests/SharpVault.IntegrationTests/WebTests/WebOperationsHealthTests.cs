// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

extern alias WebApp;

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Support;
using SharpVault.ServiceDefaults;
using WebApp::SharpVault.Web.Health;

namespace SharpVault.IntegrationTests.WebTests;

[Collection(nameof(WebTestGroup))]
public sealed class WebOperationsHealthTests(WebTestFactory factory)
{
    private const string DegradedBody = "Degraded";
    private const string HealthyBody = "Healthy";
    private const string ApiHostMarker = "sv-api-host-7c1f";
    private const string ApiBaseAddress = "https://sv-api-host-7c1f.test/";
    private const string TokenMarker = "sv-bearer-9e21";
    private const string ExceptionMarker = "sv-exception-4b77";
    private const int FloodRequests = 20;

    [Fact]
    public async Task WebHealth_ApiDown_Returns200Degraded()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var host = factory.WithApiProbe(ApiHealthProbe.Unreachable(ExceptionMarker));
        using var client = host.CreateWebClient();

        var response = await client.GetAsync(HealthEndpoints.HealthPath, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(DegradedBody, await response.Content.ReadAsStringAsync(cancellationToken));
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task WebHealth_DegradedOrUnhealthy_BodyIsOnlyTheStatusWord()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var apiDown = CreateApiDownHost();
        using var apiClient = apiDown.CreateWebClient();
        using var keyRing = CreateKeyRingHost(ApiHealthProbe.Answering(), out var keyRingProvider);
        using var keyRingClient = keyRing.CreateWebClient();
        keyRingProvider.Break(ExceptionMarker);

        var apiBody = await (await apiClient.GetAsync(HealthEndpoints.HealthPath, cancellationToken)).Content.ReadAsStringAsync(cancellationToken);
        var keyRingBody = await (await keyRingClient.GetAsync(HealthEndpoints.HealthPath, cancellationToken)).Content.ReadAsStringAsync(cancellationToken);

        Assert.Equal(DegradedBody, apiBody);
        Assert.Equal(DegradedBody, keyRingBody);
        Assert.DoesNotContain(ApiHostMarker, apiBody, StringComparison.Ordinal);
        Assert.DoesNotContain(ExceptionMarker, keyRingBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WebHealth_BrokenKeyRing_Returns200Degraded()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var host = CreateKeyRingHost(ApiHealthProbe.Answering(), out var keyRingProvider);
        using var client = host.CreateWebClient();
        keyRingProvider.Break(ExceptionMarker);

        var response = await client.GetAsync(HealthEndpoints.HealthPath, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(DegradedBody, await response.Content.ReadAsStringAsync(cancellationToken));
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task WebHealth_ApiAcceptsButNeverAnswers_Returns200DegradedWithinTwoSecondLimit()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            using var host = factory.WithApiBaseAddress($"http://127.0.0.1:{port}/");
            using var client = host.CreateWebClient();
            var stopwatch = Stopwatch.StartNew();

            var response = await client.GetAsync(HealthEndpoints.HealthPath, cancellationToken);

            stopwatch.Stop();
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(DegradedBody, await response.Content.ReadAsStringAsync(cancellationToken));
            Assert.True(stopwatch.Elapsed < ApiReachabilityHealthCheck.RequestTimeout + TimeSpan.FromSeconds(1), $"The health check took {stopwatch.Elapsed}.");
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public async Task Alive_ApiDown_StillHealthy()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var probe = ApiHealthProbe.Unreachable(ExceptionMarker);
        using var host = factory.WithApiProbe(probe);
        using var client = host.CreateWebClient();

        var response = await client.GetAsync(HealthEndpoints.AlivePath, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HealthyBody, await response.Content.ReadAsStringAsync(cancellationToken));
        Assert.Equal(0, probe.Calls);
    }

    [Fact]
    [Trait("Category", "Security")]
    [Trait("Category", "Performance")]
    public async Task WebHealth_FloodWithVaryingQueryAndHostCase_CallsTheApiAtMostOncePerFiveSeconds()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var probe = ApiHealthProbe.Answering();
        using var host = factory.WithApiProbe(probe);
        using var client = host.CreateWebClient();

        for (var i = 0; i < FloodRequests; i++)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, $"{HealthEndpoints.HealthPath}?x={Guid.NewGuid()}");
            request.Headers.Host = i % 2 == 0 ? $"H{Guid.NewGuid():N}.EXAMPLE" : "LOCALHOST";
            var response = await client.SendAsync(request, cancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Equal(1, probe.Calls);
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task WebHealth_ApiCheck_CallsAliveWithoutAuthorization()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var probe = ApiHealthProbe.Answering();
        using var host = factory.WithApiProbe(probe);
        using var client = host.CreateWebClient();
        var request = new HttpRequestMessage(HttpMethod.Get, HealthEndpoints.HealthPath);
        request.Headers.Add("Authorization", $"Bearer {TokenMarker}");

        var response = await client.SendAsync(request, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var outbound = Assert.Single(probe.Requests);
        Assert.Equal(HealthEndpoints.AlivePath, outbound.Path);
        Assert.Null(outbound.Authorization);
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task WebHealth_DegradedApiCheck_WritesNoTokenOrExceptionTextToLogs()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        factory.Logs.Clear();
        using var host = factory.WithApiProbe(ApiHealthProbe.Unreachable(ExceptionMarker));
        using var client = host.CreateWebClient();
        var request = new HttpRequestMessage(HttpMethod.Get, HealthEndpoints.HealthPath);
        request.Headers.Add("Authorization", $"Bearer {TokenMarker}");

        var response = await client.SendAsync(request, cancellationToken);

        Assert.Equal(DegradedBody, await response.Content.ReadAsStringAsync(cancellationToken));
        Assert.False(factory.Logs.ContainsText(TokenMarker), "A captured log entry contained the bearer token.");
        Assert.False(factory.Logs.ContainsText(ExceptionMarker), "A captured log entry contained the exception text.");
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task WebHealth_DegradedApiCheck_WritesNoApiAddressAboveDebug()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        factory.Logs.Clear();
        using var host = CreateApiDownHost();
        using var client = host.CreateWebClient();

        var response = await client.GetAsync(HealthEndpoints.HealthPath, cancellationToken);

        Assert.Equal(DegradedBody, await response.Content.ReadAsStringAsync(cancellationToken));
        var leak = factory.Logs.Entries.FirstOrDefault(entry => entry.Level >= LogLevel.Information && entry.Message.Contains(ApiHostMarker, StringComparison.Ordinal));
        Assert.True(leak is null, $"A captured log entry in category '{leak?.Category}' at {leak?.Level} contained the API address: {leak?.Message}");
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task WebHealth_BrokenKeyRing_WritesNoExceptionTextToLogs()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        factory.Logs.Clear();
        using var host = CreateKeyRingHost(ApiHealthProbe.Answering(), out var keyRingProvider);
        using var client = host.CreateWebClient();
        keyRingProvider.Break(ExceptionMarker);

        var response = await client.GetAsync(HealthEndpoints.HealthPath, cancellationToken);

        Assert.Equal(DegradedBody, await response.Content.ReadAsStringAsync(cancellationToken));
        Assert.False(factory.Logs.ContainsText(ExceptionMarker), "A captured log entry contained the key ring exception text.");
    }

    private WebApplicationFactory<WebApp::Program> CreateApiDownHost() =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("SharpVaultApi:BaseAddress", ApiBaseAddress);
            builder.ConfigureTestServices(services => services.AddHttpClient(ApiReachabilityHealthCheck.ClientName)
                .ConfigurePrimaryHttpMessageHandler(() => ApiHealthProbe.Unreachable(ExceptionMarker)));
        });

    private WebApplicationFactory<WebApp::Program> CreateKeyRingHost(ApiHealthProbe probe, out BreakableKeyRingProvider keyRingProvider)
    {
        var provider = new BreakableKeyRingProvider();
        keyRingProvider = provider;
        return factory.WithApiProbe(probe).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IDataProtectionProvider>(provider)));
    }
}
