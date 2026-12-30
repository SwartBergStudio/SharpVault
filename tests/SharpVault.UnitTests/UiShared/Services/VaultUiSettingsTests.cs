// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.UI.Shared.Services.Clipboard;

namespace SharpVault.UnitTests.UiShared.Services;

public sealed class VaultUiSettingsTests
{
    [Theory]
    [InlineData(9)]
    [InlineData(301)]
    public void VaultUiSettings_ApplyOutOfRange_Ignored(int seconds)
    {
        var settings = VaultUiSettings.Default;

        var applied = settings.ApplyClipboardClearDelay(TimeSpan.FromSeconds(seconds));

        Assert.False(applied);
        Assert.Equal(TimeSpan.FromSeconds(30), settings.ClipboardClearDelay);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(300)]
    public void VaultUiSettings_ApplyAtBounds_Applies(int seconds)
    {
        var settings = VaultUiSettings.Default;

        var applied = settings.ApplyClipboardClearDelay(TimeSpan.FromSeconds(seconds));

        Assert.True(applied);
        Assert.Equal(TimeSpan.FromSeconds(seconds), settings.ClipboardClearDelay);
    }
}
