// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace SharpVault.Web.DataProtection;

public static class WebDataProtectionRegistration
{
    public static IHostApplicationBuilder AddWebDataProtection(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var target = WebDataProtectionGuard.EnsureAllowed(builder.Configuration, builder.Environment);
        builder.Services.AddHostedService<DataProtectionStartupCheck>();
        var protection = builder.Services.AddDataProtection().SetApplicationName(WebDataProtectionSettings.ApplicationName);

        if (target.TableServiceUri is { } tableServiceUri)
        {
            AddTableKeyRepository(builder, tableServiceUri);
        }

        if (target.KeyVaultKeyId is { } keyVaultKeyId)
        {
            protection.ProtectKeysWithAzureKeyVault(keyVaultKeyId, new DefaultAzureCredential());
        }

        return builder;
    }

    private static void AddTableKeyRepository(IHostApplicationBuilder builder, Uri tableServiceUri)
    {
        builder.Services.AddSingleton(DataProtectionTableClient.Create(tableServiceUri));
        var requireEncryptedKeys = !builder.Environment.IsDevelopment();
        builder.Services.AddOptions<KeyManagementOptions>()
            .Configure<DataProtectionTableClient, ILogger<TableXmlRepository>>((options, tableClient, logger) =>
                options.XmlRepository = new TableXmlRepository(tableClient.Client, requireEncryptedKeys, logger));
    }
}
