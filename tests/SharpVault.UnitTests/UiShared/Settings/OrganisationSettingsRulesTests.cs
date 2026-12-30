// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Features.Settings.Common;
using SharpVault.UI.Shared.Components.Settings;

namespace SharpVault.UnitTests.UiShared.Settings;

[Trait("Category", "Security")]
public sealed class OrganisationSettingsRulesTests
{
    [Fact]
    public void SettingsUiRules_MatchSettingsLimits()
    {
        Assert.Equal(SettingsLimits.LinkMaxLifetimeMinutesMin, OrganisationSettingsRules.LinkMaxLifetime.Minimum);
        Assert.Equal(SettingsLimits.LinkMaxLifetimeMinutesMax, OrganisationSettingsRules.LinkMaxLifetime.Maximum);
        Assert.Equal(SettingsLimits.TransferRequestLifetimeMinutesMin, OrganisationSettingsRules.TransferRequestLifetime.Minimum);
        Assert.Equal(SettingsLimits.TransferRequestLifetimeMinutesMax, OrganisationSettingsRules.TransferRequestLifetime.Maximum);
        Assert.Equal(SettingsLimits.IdleLockTimeoutSecondsMin, OrganisationSettingsRules.IdleLockTimeout.Minimum);
        Assert.Equal(SettingsLimits.IdleLockTimeoutSecondsMax, OrganisationSettingsRules.IdleLockTimeout.Maximum);
        Assert.Equal(SettingsLimits.ClipboardClearSecondsMin, OrganisationSettingsRules.ClipboardClearDelay.Minimum);
        Assert.Equal(SettingsLimits.ClipboardClearSecondsMax, OrganisationSettingsRules.ClipboardClearDelay.Maximum);
    }
}
