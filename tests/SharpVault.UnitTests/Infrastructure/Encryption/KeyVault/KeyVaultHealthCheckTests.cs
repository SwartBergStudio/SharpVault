// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Time.Testing;
using SharpVault.Infrastructure.Encryption.KeyVault;

namespace SharpVault.UnitTests.Infrastructure.Encryption.KeyVault;

[Collection(nameof(KeyVaultHealthCheckTests))]
public sealed class KeyVaultHealthCheckTests
{
    [Theory]
    [InlineData(4, HealthStatus.Degraded)]
    [InlineData(6, HealthStatus.Healthy)]
    public async Task CheckHealthAsync_FailureAgeDecidesStatus(int minutesSinceFailure, HealthStatus expected)
    {
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var state = new KeyVaultHealthState();
        state.RecordFailure(time.GetUtcNow().AddMinutes(-minutesSinceFailure));
        var check = new KeyVaultHealthCheck(state, time);

        var result = await check.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        Assert.Equal(expected, result.Status);
    }
}
