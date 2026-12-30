// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

extern alias WebApp;

using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using SharpVault.ServiceDefaults.Hosting;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Support;
using WebApp::SharpVault.Web;
using WebApp::SharpVault.Web.OneTimeLinks;
using WebApp::SharpVault.Web.Security;

namespace SharpVault.IntegrationTests.WebTests;

[Collection(nameof(WebTestGroup))]
[Trait("Category", "Security")]
public sealed class ForwardedClientAddressWebTests(WebTestFactory factory)
{
    private const string TrustedProxy = "10.0.0.1";
    private const string UntrustedPeer = "192.0.2.10";
    private const string ForgedAddress = "6.6.6.6";
    private const string VisitorAddress = "203.0.113.7";
    private const string ForwardedForHeader = "X-Forwarded-For";

    public static TheoryData<string, string, string> ClientAddressRows() => new()
    {
        { UntrustedPeer, ForgedAddress, UntrustedPeer },
        { TrustedProxy, VisitorAddress, VisitorAddress },
    };

    [Theory]
    [MemberData(nameof(ClientAddressRows))]
    public async Task LinkOpen_UntrustedPeerForwardedFor_BucketIsConnection(string peer, string forwardedFor, string expected)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var gateway = new RecordingOneTimeLinkGateway();
        using var forwarded = factory.WithWebHostBuilder(builder =>
        {
            ConfigureTrustedProxy(builder);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IOneTimeLinkGatewayClient>();
                services.AddSingleton<IOneTimeLinkGatewayClient>(gateway);
            });
        });
        using var client = forwarded.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });
        var route = WebRoutes.OneTimeLinkOpen.Replace("{linkId}", Guid.NewGuid().ToString(OneTimeLinkRelayRules.LinkIdFormat));
        using var request = new HttpRequestMessage(HttpMethod.Post, route);
        request.Headers.Add(OneTimeLinkRelayRules.LinkOpenHeader, OneTimeLinkRelayRules.LinkOpenHeaderValue);
        request.Headers.Add(LoopbackStartupFilter.RemoteAddressHeader, peer);
        request.Headers.Add(ForwardedForHeader, forwardedFor);

        using var response = await client.SendAsync(request, cancellationToken);

        Assert.Equal(expected, gateway.ClientIp);
    }

    [Fact]
    public async Task ForwardedFor_UntrustedPeer_AuditIpIsConnection()
    {
        var address = await CapturedAddressAsync(UntrustedPeer, ForgedAddress);

        Assert.Equal(UntrustedPeer, address);
    }

    [Fact]
    public async Task ForwardedFor_TrustedProxy_CaptureClaimHoldsVisitorAddress()
    {
        var address = await CapturedAddressAsync(TrustedProxy, VisitorAddress);

        Assert.Equal(VisitorAddress, address);
    }

    private static async Task<string> CapturedAddressAsync(string peer, string forwardedFor)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Development });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ForwardedHeaders:Enabled"] = "true",
            ["ForwardedHeaders:KnownProxies:0"] = TrustedProxy,
        });
        builder.AddProductionHosting();
        var app = builder.Build();
        app.UseProductionHosting();
        app.Use(async (context, next) =>
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user")], "test"));
            await next();
        });
        app.UseClientAddressCapture();
        app.MapGet("/", (HttpContext context) => ClientAddressClaim.Read(context.User) ?? string.Empty);
        await app.StartAsync(cancellationToken);
        try
        {
            var server = app.Services.GetRequiredService<IServer>() as TestServer
                ?? throw new InvalidOperationException("The test host is not a TestServer.");
            using var client = new HttpClient(server.CreateHandler(context => context.Connection.RemoteIpAddress = IPAddress.Parse(peer)))
            {
                BaseAddress = new Uri("https://localhost"),
            };
            client.DefaultRequestHeaders.Add(ForwardedForHeader, forwardedFor);

            return await client.GetStringAsync("/", cancellationToken);
        }
        finally
        {
            await app.StopAsync(cancellationToken);
            await app.DisposeAsync();
        }
    }

    private static void ConfigureTrustedProxy(IWebHostBuilder builder)
    {
        builder.UseSetting("ForwardedHeaders:Enabled", "true");
        builder.UseSetting("ForwardedHeaders:KnownProxies:0", TrustedProxy);
    }

    private sealed class RecordingOneTimeLinkGateway : IOneTimeLinkGatewayClient
    {
        public string? ClientIp { get; private set; }

        public Task<OneTimeLinkOpenResult> OpenAsync(Guid linkId, string clientIp, string userAgent, CancellationToken cancellationToken)
        {
            ClientIp = clientIp;
            return Task.FromResult(OneTimeLinkOpenResult.Unavailable);
        }
    }
}
