// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Cryptography;
using SharpVault.Backup.Crypto;
using SharpVault.Backup.Errors;

namespace SharpVault.UnitTests.DataBackup;

[Trait("Category", "Security")]
[Collection(nameof(BackupUnitGroup))]
public sealed class BackupKeyTextTests
{
    [Theory]
    [InlineData(31, false)]
    [InlineData(32, true)]
    [InlineData(33, false)]
    public void KeyText_IsValid_AcceptsOnlyExactly32Bytes(int length, bool expected)
    {
        var text = Convert.ToBase64String(RandomNumberGenerator.GetBytes(length));

        Assert.Equal(expected, BackupKeyText.IsValid(text));
    }

    [Fact]
    public void KeyText_MissingOrNotBase64_IsRefused()
    {
        Assert.False(BackupKeyText.IsValid(null));
        Assert.False(BackupKeyText.IsValid("not base64!"));
        Assert.Throws<BackupRefusedException>(() => BackupKeyText.Decode("not base64!"));
    }
}
