// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Infrastructure.Encryption;
using SharpVault.UnitTests.Support;
using SharpVault.UnitTests.Support.Encryption;

namespace SharpVault.UnitTests.Infrastructure.Encryption.KeyVault;

[Collection(nameof(KeyVaultRefreshIntervalValidationTests))]
public sealed class KeyVaultRefreshIntervalValidationTests
{
    private const string KeyId = "https://sharpvault-test.vault.azure.net/keys/sharpvault-kek";

    public static TheoryData<int, bool> RefreshIntervalSeconds => new()
    {
        { 299, false },
        { 300, true },
        { 86400, true },
        { 86401, false },
    };

    [Theory]
    [MemberData(nameof(RefreshIntervalSeconds))]
    public void Options_RefreshInterval_RejectsBelowFiveMinutesAndAboveOneDay(int seconds, bool accepted)
    {
        var validator = new EncryptionOptionsValidator(HostEnvironments.Named("Production"));
        var options = new EncryptionOptions
        {
            KeyVaultKeyId = KeyId,
            KeyVaultRefreshInterval = TimeSpan.FromSeconds(seconds),
        };

        var result = validator.Validate(null, options);

        Assert.Equal(accepted, result.Succeeded);
        Assert.Equal(accepted ? null : EncryptionMessageText.KeyVaultRefreshIntervalInvalid, result.FailureMessage);
    }
}
