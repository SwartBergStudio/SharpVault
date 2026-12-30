// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Features.KeyRotation;

namespace SharpVault.UnitTests.Application.KeyRotation;

public sealed class KeyRewrapTextTests
{
    [Fact]
    public void KeyRewrapText_Format()
    {
        Assert.Equal(
            "Rewrapped 3 data keys to kek-v2; 1 conflicts, 2 unreadable, 4 owners skipped",
            KeyRewrapText.Summary(3, 1, 2, 4, "kek-v2"));
        Assert.Equal("All data keys use kek-v2", KeyRewrapText.AllUseCurrent("kek-v2"));
        Assert.Equal(
            "2 data keys could not be read and still use an older key. Keep every older key version enabled.",
            KeyRewrapText.Incomplete(2));
    }
}
