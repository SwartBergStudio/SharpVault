// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

extern alias WebApp;

using Azure.Core;
using Azure.Core.Pipeline;
using Azure.Data.Tables;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Storage;
using WebApp::SharpVault.Web.DataProtection;

namespace SharpVault.IntegrationTests.DataProtection;

public static class DataProtectionTestHosts
{
    public const string SharedTableUri = "https://sharpvaultdp.table.core.windows.net/";

    public static TableClient TableFor(ApiTestFactory api, StorageRequestRecorder? recorder = null)
    {
        ArgumentNullException.ThrowIfNull(api);

        var options = new TableClientOptions();
        if (recorder is not null)
        {
            options.AddPolicy(recorder, HttpPipelinePosition.PerCall);
        }

        return new TableClient(api.AzuriteConnectionString, TableNames.DataProtectionKeys, options);
    }

    public static WebApplicationFactory<WebApp::Program> WithDataProtectionTable(this WebTestFactory web, TableClient table)
    {
        ArgumentNullException.ThrowIfNull(web);
        ArgumentNullException.ThrowIfNull(table);

        return web.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(WebDataProtectionSettings.TableServiceUriKey, SharedTableUri);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DataProtectionTableClient>();
                services.AddSingleton(new DataProtectionTableClient(table));
            });
        });
    }
}
