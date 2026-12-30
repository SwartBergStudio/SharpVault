// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using SharpVault.ServiceDefaults.Hosting;

namespace SharpVault.UnitTests.ServiceDefaults.Hosting;

[Trait("Category", "Security")]
public sealed class ProductionHostingGuardTests
{
    private const string ValidAllowedHosts = "vault.contoso.com;localhost";
    private const string ValidProxy = "10.0.0.1";

    public static TheoryData<string, string?, string> Rows() => new()
    {
        { "ForwardedHeaders:Enabled", null, ProductionHostingMessages.ForwardedHeadersEnabledRequired },
        { "ForwardedHeaders:KnownNetworks:0", "0.0.0.0/0", ProductionHostingMessages.ForwardedHeadersTrustsAll },
        { "ForwardedHeaders:KnownNetworks:0", "::/0", ProductionHostingMessages.ForwardedHeadersTrustsAll },
        { "ForwardedHeaders:KnownProxies:0", "0.0.0.0", ProductionHostingMessages.ForwardedHeadersTrustsAll },
        { "ForwardedHeaders:KnownProxies:0", "::", ProductionHostingMessages.ForwardedHeadersTrustsAll },
        { "ForwardedHeaders:KnownProxies:0", null, ProductionHostingMessages.ForwardedHeadersProxiesRequired },
        { "ForwardedHeaders:KnownProxies:0", "not-an-address", ProductionHostingMessages.ForwardedHeadersEntryInvalid },
        { "ForwardedHeaders:KnownNetworks:0", "10.0.0.0/33", ProductionHostingMessages.ForwardedHeadersEntryInvalid },
        { "ForwardedHeaders:ForwardLimit", "0", ProductionHostingMessages.ForwardLimitOutOfRange },
        { "ForwardedHeaders:ForwardLimit", "6", ProductionHostingMessages.ForwardLimitOutOfRange },
        { "ForwardedHeaders:ForwardLimit", "many", ProductionHostingMessages.ForwardedHeadersUnreadable },
        { "FORWARDEDHEADERS_ENABLED", "true", ProductionHostingMessages.ForwardedHeadersFlagNotAllowed },
        { "AllowedHosts", null, ProductionHostingMessages.AllowedHostsRequired },
        { "AllowedHosts", "   ", ProductionHostingMessages.AllowedHostsRequired },
        { "AllowedHosts", "*", ProductionHostingMessages.AllowedHostsWildcard },
        { "AllowedHosts", "*.contoso.com", ProductionHostingMessages.AllowedHostsWildcard },
        { "AllowedHosts", "a.com;*", ProductionHostingMessages.AllowedHostsWildcard },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void ProductionHostingGuard_Rows(string key, string? value, string expectedMessage)
    {
        var settings = WithSetting(ValidProductionSettings(), key, value);

        var exception = Assert.Throws<InvalidOperationException>(() =>
            ProductionHostingGuard.EnsureAllowed(Configuration(settings), Production()));

        Assert.Equal(expectedMessage, exception.Message);
    }

    [Theory]
    [InlineData("vault.contoso.com;localhost")]
    [InlineData("vault.contoso.com")]
    public void ProductionHostingGuard_AllowedHosts_Rows(string allowedHosts)
    {
        var settings = ValidProductionSettings();
        settings["AllowedHosts"] = allowedHosts;

        ProductionHostingGuard.EnsureAllowed(Configuration(settings), Production());
    }

    [Fact]
    public void ProductionHostingGuard_ForwardingDisabledWithAllowedHosts_Allows()
    {
        var settings = WithSetting(ValidProductionSettings(), "ForwardedHeaders:KnownProxies:0", null);
        settings["ForwardedHeaders:Enabled"] = "false";

        ProductionHostingGuard.EnsureAllowed(Configuration(settings), Production());
    }

    [Fact]
    public void ProductionHostingGuard_DevelopmentWithNoSettings_Allows()
    {
        ProductionHostingGuard.EnsureAllowed(Configuration(new Dictionary<string, string?>()), Development());
    }

    [Fact]
    public void ProductionHostingGuard_DevelopmentWithWildcardHosts_Allows()
    {
        ProductionHostingGuard.EnsureAllowed(Configuration(new Dictionary<string, string?> { ["AllowedHosts"] = "*" }), Development());
    }

    private static Dictionary<string, string?> ValidProductionSettings() => new()
    {
        ["AllowedHosts"] = ValidAllowedHosts,
        ["ForwardedHeaders:Enabled"] = "true",
        ["ForwardedHeaders:KnownProxies:0"] = ValidProxy,
        ["ForwardedHeaders:ForwardLimit"] = "1",
    };

    private static Dictionary<string, string?> WithSetting(Dictionary<string, string?> settings, string key, string? value)
    {
        if (value is null)
        {
            settings.Remove(key);
        }
        else
        {
            settings[key] = value;
        }

        return settings;
    }

    private static IConfiguration Configuration(Dictionary<string, string?> settings) =>
        new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

    private static IHostEnvironment Production() => Environment(Environments.Production);

    private static IHostEnvironment Development() => Environment(Environments.Development);

    private static IHostEnvironment Environment(string name)
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(name);
        return environment;
    }
}
