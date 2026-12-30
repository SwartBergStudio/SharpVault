// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Aspire.Azure.Data.Tables;
using Azure.Core;
using Azure.Core.Pipeline;
using Azure.Data.Tables;
using Azure.Identity;
using Microsoft.Extensions.Azure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace SharpVault.Infrastructure.Storage;

public static class TableStorageRegistration
{
    public static IHostApplicationBuilder AddSharpVaultTableServiceClient(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddAzureTableServiceClient(
            TableStorageConnection.Name,
            settings => ConfigureTableStorageSettings(settings, builder.Environment),
            clientBuilder => clientBuilder.ConfigureOptions(AddRegisteredPipelinePolicies));

        return builder;
    }

    private static void ConfigureTableStorageSettings(AzureDataTablesSettings settings, IHostEnvironment environment)
    {
        TableStorageSettingsGuard.EnsureAllowed(settings, environment);
        settings.Credential ??= new DefaultAzureCredential();
    }

    private static void AddRegisteredPipelinePolicies(TableClientOptions options, IServiceProvider services)
    {
        foreach (var policy in services.GetServices<HttpPipelinePolicy>())
        {
            options.AddPolicy(policy, HttpPipelinePosition.PerCall);
        }

        options.AddPolicy(new WriteAttemptPolicy(), HttpPipelinePosition.PerRetry);
        if (services.GetService<HttpPipelineTransport>() is { } transport)
        {
            options.Transport = transport;
        }
    }
}
