// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Api.RateLimiting;

namespace SharpVault.UnitTests.Api.RateLimiting;

public sealed class VaultRateLimitOptionsDefaultsTests
{
    [Fact]
    public void Options_SharedReveals_DefaultsOn()
    {
        var options = new VaultRateLimitOptions();

        Assert.True(options.SharedReveals);
    }
}
