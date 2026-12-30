// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using NSubstitute;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Features.OneTimeLinks.Common;
using SharpVault.Application.Features.Settings.Common;
using SharpVault.UnitTests.Support;

namespace SharpVault.UnitTests.OneTimeLinks;

[Trait("Category", "Security")]
public sealed class StoredOneTimeLinkPolicyTests
{
    private readonly IOneTimeLinkAvailability _availability = Substitute.For<IOneTimeLinkAvailability>();

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public async Task GetAsync_EnabledOnlyWhenSettingAndGatewayAreOn(bool stored, bool available, bool expected)
    {
        var settings = new StubSettingsProvider(StubSettingsProvider.DefaultSettings with
        {
            OneTimeLinksEnabled = stored,
            OneTimeLinkMaxLifetime = TimeSpan.FromHours(3),
        });
        _availability.IsAvailable.Returns(available);

        var result = await new StoredOneTimeLinkPolicy(settings, _availability).GetAsync(TestContext.Current.CancellationToken);

        Assert.Equal(expected, result.Enabled);
        Assert.Equal(TimeSpan.FromHours(3), result.MaxLifetime);
    }

    [Fact]
    public async Task StoredOneTimeLinkPolicy_GatewayMissing_Disabled()
    {
        var settings = new StubSettingsProvider(StubSettingsProvider.DefaultSettings with { OneTimeLinksEnabled = true });
        _availability.IsAvailable.Returns(false);

        var result = await new StoredOneTimeLinkPolicy(settings, _availability).GetAsync(TestContext.Current.CancellationToken);

        Assert.False(result.Enabled);
    }
}
