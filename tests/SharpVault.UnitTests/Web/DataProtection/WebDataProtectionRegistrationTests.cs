// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

extern alias WebApp;

using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using WebApp::SharpVault.Web.DataProtection;

namespace SharpVault.UnitTests.Web.DataProtection;

[Trait("Category", "Security")]
public sealed class WebDataProtectionRegistrationTests
{
    private const string TableUri = "https://sharpvaultdp.table.core.windows.net/";
    private const string KeyId = "https://sharpvaultdp.vault.azure.net/keys/sharpvault-web-dataprotection";

    [Fact]
    public void Startup_WebProductionWithoutDataProtection_FailsWithConstantMessage()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = Environments.Production });

        var exception = Assert.Throws<InvalidOperationException>(() => builder.AddWebDataProtection());

        Assert.Equal(WebDataProtectionMessages.TableServiceUriRequired, exception.Message);
    }

    [Fact]
    public void AddWebDataProtection_Production_UsesTableRepositoryAndKeyVaultEncryptor()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = Environments.Production });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            [WebDataProtectionSettings.TableServiceUriKey] = TableUri,
            [WebDataProtectionSettings.KeyVaultKeyIdKey] = KeyId,
        });
        builder.AddWebDataProtection();
        using var host = builder.Build();

        var options = host.Services.GetRequiredService<IOptions<KeyManagementOptions>>().Value;

        Assert.IsType<TableXmlRepository>(options.XmlRepository);
        Assert.NotNull(options.XmlEncryptor);
    }
}
