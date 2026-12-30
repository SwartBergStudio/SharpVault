// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace SharpVault.Web.Health;

public sealed class ApiReachabilityHealthCheck(IHttpClientFactory httpClientFactory) : IHealthCheck
{
    public const string CheckName = "api";
    public const string ClientName = "sharpvault-api-health";
    public const string AliveRoute = "alive";
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(2);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(RequestTimeout);
            using var response = await httpClientFactory.CreateClient(ClientName).GetAsync(AliveRoute, timeout.Token);
            return response.IsSuccessStatusCode ? HealthCheckResult.Healthy() : HealthCheckResult.Degraded();
        }
        catch (Exception)
        {
            return HealthCheckResult.Degraded();
        }
    }
}
