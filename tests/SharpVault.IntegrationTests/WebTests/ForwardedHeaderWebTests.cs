// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

extern alias WebApp;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Support;

namespace SharpVault.IntegrationTests.WebTests;

[Collection(nameof(WebTestGroup))]
[Trait("Category", "Security")]
public sealed class ForwardedHeaderWebTests(WebTestFactory factory)
{
    private const string TrustedProxy = "10.0.0.1";
    private const string UntrustedPeer = "192.0.2.10";
    private const string SignInPath = "/account/sign-in";
    private const string HttpsCallback = "https://localhost/signin-oidc";
    private const string HttpCallback = "http://localhost/signin-oidc";
    private const string RedirectUriParameter = "redirect_uri";

    [Fact]
    public async Task ForwardedHost_TrustedProxy_HostUnchanged()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var forwarded = factory.WithWebHostBuilder(ConfigureTrustedProxy);
        using var client = CreateClient(forwarded, "https://localhost");
        client.DefaultRequestHeaders.Add(LoopbackStartupFilter.RemoteAddressHeader, TrustedProxy);
        client.DefaultRequestHeaders.Add("X-Forwarded-Host", "evil.example");

        var response = await client.GetAsync(SignInPath, cancellationToken);

        WebTestSupport.AssertTenantAuthorizeRedirect(response);
        Assert.Equal(HttpsCallback, WebTestSupport.QueryValue(response.Headers.Location, RedirectUriParameter));
    }

    [Fact]
    public async Task ForwardedProto_TrustedProxy_ChallengeRedirectUriIsHttps()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var forwarded = factory.WithWebHostBuilder(ConfigureTrustedProxy);
        using var client = CreateClient(forwarded, "http://localhost");
        client.DefaultRequestHeaders.Add(LoopbackStartupFilter.RemoteAddressHeader, TrustedProxy);
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");

        var response = await client.GetAsync(SignInPath, cancellationToken);

        WebTestSupport.AssertTenantAuthorizeRedirect(response);
        Assert.Equal(HttpsCallback, WebTestSupport.QueryValue(response.Headers.Location, RedirectUriParameter));
    }

    [Fact]
    public async Task ForwardedProto_UntrustedPeer_Ignored()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var forwarded = factory.WithWebHostBuilder(ConfigureTrustedProxy);
        using var client = CreateClient(forwarded, "http://localhost");
        client.DefaultRequestHeaders.Add(LoopbackStartupFilter.RemoteAddressHeader, UntrustedPeer);
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");

        var response = await client.GetAsync(SignInPath, cancellationToken);

        WebTestSupport.AssertTenantAuthorizeRedirect(response);
        Assert.Equal(HttpCallback, WebTestSupport.QueryValue(response.Headers.Location, RedirectUriParameter));
    }

    private static HttpClient CreateClient(WebApplicationFactory<WebApp::Program> host, string baseAddress) =>
        host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri(baseAddress),
            AllowAutoRedirect = false,
        });

    private static void ConfigureTrustedProxy(IWebHostBuilder builder)
    {
        builder.UseSetting("ForwardedHeaders:Enabled", "true");
        builder.UseSetting("ForwardedHeaders:KnownProxies:0", TrustedProxy);
    }
}
