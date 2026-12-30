// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace SharpVault.Web.Health;

public sealed class DataProtectionHealthCheck(IDataProtectionProvider dataProtectionProvider) : IHealthCheck
{
    public const string CheckName = "data-protection";
    public const string Purpose = "SharpVault.Health";
    public const int ProbeLength = 16;

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(RoundTrips() ? HealthCheckResult.Healthy() : HealthCheckResult.Degraded());

    private bool RoundTrips()
    {
        try
        {
            var protector = dataProtectionProvider.CreateProtector(Purpose);
            var probe = RandomNumberGenerator.GetBytes(ProbeLength);
            var unprotected = protector.Unprotect(protector.Protect(probe));
            return CryptographicOperations.FixedTimeEquals(probe, unprotected);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
