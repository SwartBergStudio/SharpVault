// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SharpVault.ServiceDefaults.Hosting;

namespace SharpVault.UnitTests.ServiceDefaults.Hosting;

[Trait("Category", "Security")]
public sealed class ForwardedHeadersOptionsTests
{
    [Fact]
    public void ForwardedHeadersOptions_Configured_ClearsDefaultsAndAddsOnlyConfigured()
    {
        var settings = new Dictionary<string, string?>
        {
            ["AllowedHosts"] = "vault.contoso.com",
            ["ForwardedHeaders:Enabled"] = "true",
            ["ForwardedHeaders:KnownProxies:0"] = "10.0.0.1",
            ["ForwardedHeaders:KnownNetworks:0"] = "172.16.0.0/12",
            ["ForwardedHeaders:ForwardLimit"] = "2",
        };
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = Environments.Production });
        builder.Configuration.AddInMemoryCollection(settings);
        builder.AddProductionHosting();
        using var host = builder.Build();

        var options = host.Services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;

        Assert.Equal(ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto, options.ForwardedHeaders);
        Assert.Equal(IPAddress.Parse("10.0.0.1"), Assert.Single(options.KnownProxies));
        Assert.Equal(new System.Net.IPNetwork(IPAddress.Parse("172.16.0.0"), 12), Assert.Single(options.KnownIPNetworks));
        Assert.Equal(2, options.ForwardLimit);
    }
}
