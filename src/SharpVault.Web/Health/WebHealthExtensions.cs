// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using SharpVault.Web.Api;

namespace SharpVault.Web.Health;

public static class WebHealthExtensions
{
    public static IHostApplicationBuilder AddWebHealthChecks(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddHttpClient(
            ApiReachabilityHealthCheck.ClientName,
            (services, client) => client.BaseAddress = services.GetRequiredService<IOptions<SharpVaultApiOptions>>().Value.BaseAddress)
            .RemoveAllResilienceHandlers();
        builder.Services.AddHealthChecks()
            .AddCheck<ApiReachabilityHealthCheck>(ApiReachabilityHealthCheck.CheckName)
            .AddCheck<DataProtectionHealthCheck>(DataProtectionHealthCheck.CheckName);
        return builder;
    }
}
