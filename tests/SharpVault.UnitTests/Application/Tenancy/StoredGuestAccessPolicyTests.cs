// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Features.Settings.Common;
using SharpVault.Application.Features.Tenancy;
using SharpVault.UnitTests.Support;

namespace SharpVault.UnitTests.Application.Tenancy;

[Trait("Category", "Security")]
public sealed class StoredGuestAccessPolicyTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AreGuestsAllowedAsync_ReturnsTheStoredSetting(bool allowGuests)
    {
        var settings = new StubSettingsProvider(StubSettingsProvider.DefaultSettings with { AllowGuests = allowGuests });

        var allowed = await new StoredGuestAccessPolicy(settings).AreGuestsAllowedAsync(TestContext.Current.CancellationToken);

        Assert.Equal(allowGuests, allowed);
    }
}
