// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

extern alias WebApp;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using SharpVault.Infrastructure.Storage;
using WebApp::SharpVault.Web.DataProtection;

namespace SharpVault.UnitTests.Web.DataProtection;

[Trait("Category", "Security")]
public sealed class WebDataProtectionGuardTests
{
    private const string ValidTable = "https://sharpvaultdp.table.core.windows.net/";
    private const string ValidKey = "https://sharpvaultdp.vault.azure.net/keys/sharpvault-web-dataprotection";

    public static TheoryData<string, string, string> ProductionRows() => new()
    {
        { WebDataProtectionSettings.TableServiceUriKey, null!, WebDataProtectionMessages.TableServiceUriRequired },
        { WebDataProtectionSettings.KeyVaultKeyIdKey, null!, WebDataProtectionMessages.KeyVaultKeyIdRequired },
        { WebDataProtectionSettings.TableServiceUriKey, "http://sharpvaultdp.table.core.windows.net/", WebDataProtectionMessages.TableServiceUriInvalid },
        { WebDataProtectionSettings.TableServiceUriKey, "https://sharpvaultdp.table.core.windows.net/?sv=2024-01-01&sig=abc", WebDataProtectionMessages.TableServiceUriInvalid },
        { WebDataProtectionSettings.TableServiceUriKey, "https://sharpvaultdp.table.core.windows.net/?", WebDataProtectionMessages.TableServiceUriInvalid },
        { WebDataProtectionSettings.TableServiceUriKey, "https://account:AccountKey@sharpvaultdp.table.core.windows.net/", WebDataProtectionMessages.TableServiceUriInvalid },
        { WebDataProtectionSettings.TableServiceUriKey, "DefaultEndpointsProtocol=https;AccountName=sharpvaultdp;AccountKey=abc", WebDataProtectionMessages.TableServiceUriInvalid },
        { WebDataProtectionSettings.TableServiceUriKey, "https://sharpvaultdp.table.core.windows.net/tables", WebDataProtectionMessages.TableServiceUriInvalid },
        { WebDataProtectionSettings.KeyVaultKeyIdKey, "http://sharpvaultdp.vault.azure.net/keys/sharpvault-web-dataprotection", WebDataProtectionMessages.KeyVaultKeyIdInvalid },
        { WebDataProtectionSettings.KeyVaultKeyIdKey, "https://sharpvaultdp.vault.azure.net/secrets/sharpvault-web-dataprotection", WebDataProtectionMessages.KeyVaultKeyIdInvalid },
        { WebDataProtectionSettings.KeyVaultKeyIdKey, "https://sharpvaultdp.vault.azure.net/keys/sharpvault-web-dataprotection?version=1", WebDataProtectionMessages.KeyVaultKeyIdInvalid },
        { WebDataProtectionSettings.KeyVaultKeyIdKey, "https://user@sharpvaultdp.vault.azure.net/keys/sharpvault-web-dataprotection", WebDataProtectionMessages.KeyVaultKeyIdInvalid },
    };

    [Theory]
    [MemberData(nameof(ProductionRows))]
    public void WebDataProtectionGuard_Rows(string key, string value, string expectedMessage)
    {
        var settings = new Dictionary<string, string?>
        {
            [WebDataProtectionSettings.TableServiceUriKey] = ValidTable,
            [WebDataProtectionSettings.KeyVaultKeyIdKey] = ValidKey,
        };
        settings[key] = value;

        var exception = Assert.Throws<InvalidOperationException>(() =>
            WebDataProtectionGuard.EnsureAllowed(Configuration(settings), Environment(Environments.Production)));

        Assert.Equal(expectedMessage, exception.Message);
        if (value is not null)
        {
            Assert.DoesNotContain(value, exception.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void WebDataProtectionGuard_ValidProductionSettings_ReturnsBothTargets()
    {
        var settings = new Dictionary<string, string?>
        {
            [WebDataProtectionSettings.TableServiceUriKey] = ValidTable,
            [WebDataProtectionSettings.KeyVaultKeyIdKey] = ValidKey,
        };

        var target = WebDataProtectionGuard.EnsureAllowed(Configuration(settings), Environment(Environments.Production));

        Assert.Equal(new Uri(ValidTable), target.TableServiceUri);
        Assert.Equal(new Uri(ValidKey), target.KeyVaultKeyId);
    }

    public static TheoryData<string, string, string?> DevelopmentRows() => new()
    {
        { WebDataProtectionSettings.TableServiceUriKey, ValidTable, null },
        { WebDataProtectionSettings.KeyVaultKeyIdKey, ValidKey, WebDataProtectionMessages.KeyVaultKeyIdWithoutTable },
        { WebDataProtectionSettings.TableServiceUriKey, "http://sharpvaultdp.table.core.windows.net/", WebDataProtectionMessages.TableServiceUriInvalid },
    };

    [Theory]
    [MemberData(nameof(DevelopmentRows))]
    public void WebDataProtectionGuard_DevelopmentRows(string key, string value, string? expectedMessage)
    {
        var settings = new Dictionary<string, string?> { [key] = value };
        var configuration = Configuration(settings);
        var environment = Environment(Environments.Development);

        if (expectedMessage is null)
        {
            var target = WebDataProtectionGuard.EnsureAllowed(configuration, environment);
            Assert.NotNull(target.TableServiceUri);
            Assert.Null(target.KeyVaultKeyId);
            return;
        }

        var exception = Assert.Throws<InvalidOperationException>(() => WebDataProtectionGuard.EnsureAllowed(configuration, environment));
        Assert.Equal(expectedMessage, exception.Message);
    }

    [Fact]
    public void WebDataProtectionGuard_DevelopmentWithNothingSet_ReturnsNoTargets()
    {
        var target = WebDataProtectionGuard.EnsureAllowed(Configuration(new Dictionary<string, string?>()), Environment(Environments.Development));

        Assert.Null(target.TableServiceUri);
        Assert.Null(target.KeyVaultKeyId);
    }

    [Fact]
    public void WebDataProtectionSettings_TableName_PinsTheDataProtectionKeysTable()
    {
        Assert.Equal(TableNames.DataProtectionKeys, WebDataProtectionSettings.TableName);
    }

    private static IConfiguration Configuration(Dictionary<string, string?> settings) =>
        new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

    private static IHostEnvironment Environment(string name)
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(name);
        return environment;
    }
}
