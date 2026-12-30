// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

extern alias WebApp;

using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using SharpVault.IntegrationTests.Factories;
using WebApp::SharpVault.Web.Health;

namespace SharpVault.IntegrationTests.Support;

public static class WebHealthHosts
{
    public static WebApplicationFactory<WebApp::Program> WithApiProbe(this WebTestFactory factory, ApiHealthProbe probe) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddHttpClient(ApiReachabilityHealthCheck.ClientName)
                .ConfigurePrimaryHttpMessageHandler(() => probe)));

    public static WebApplicationFactory<WebApp::Program> WithApiBaseAddress(this WebTestFactory factory, string baseAddress) =>
        factory.WithWebHostBuilder(builder => builder.UseSetting("SharpVaultApi:BaseAddress", baseAddress));

    public static HttpClient CreateWebClient(this WebApplicationFactory<WebApp::Program> host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });
}
