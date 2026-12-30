// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace SharpVault.Infrastructure.Encryption.KeyVault;

public sealed class KeyVaultHealthCheck(KeyVaultHealthState healthState, TimeProvider timeProvider) : IHealthCheck
{
    public const string CheckName = "key-vault";

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var result = healthState.IsFailing(timeProvider.GetUtcNow())
            ? HealthCheckResult.Degraded()
            : HealthCheckResult.Healthy();
        return Task.FromResult(result);
    }
}
