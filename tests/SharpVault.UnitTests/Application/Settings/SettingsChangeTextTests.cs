// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Features.Settings.Common;
using SharpVault.UnitTests.Support;

namespace SharpVault.UnitTests.Application.Settings;

[Trait("Category", "Security")]
public sealed class SettingsChangeTextTests
{
    [Fact]
    public void ChangeText_TwoFieldsChanged_ListsOnlyThose()
    {
        var before = StubSettingsProvider.DefaultSettings;
        var after = before with
        {
            AllowGuests = true,
            IdleLockTimeout = TimeSpan.FromMinutes(10),
        };

        var text = SettingsChangeText.Describe(before, after);

        Assert.Equal("AllowGuests: False -> True; IdleLockTimeoutSeconds: 900 -> 600", text);
    }

    [Fact]
    public void ChangeText_NoChange_IsEmpty()
    {
        var settings = StubSettingsProvider.DefaultSettings;

        Assert.Empty(SettingsChangeText.Describe(settings, settings));
    }
}
