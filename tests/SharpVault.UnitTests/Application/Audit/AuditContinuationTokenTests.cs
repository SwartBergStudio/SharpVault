// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Common.Models;

namespace SharpVault.UnitTests.Application.Audit;

public sealed class AuditContinuationTokenTests
{
    [Theory]
    [InlineData("m202601")]
    [InlineData("m202601teA")]
    public void TryGetAuditCursor_ValidForms_ReturnsTrue(string token)
    {
        Assert.True(ContinuationTokens.TryGetAuditCursor(token, out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("m2026")]
    [InlineData("x202601")]
    [InlineData("m202601t")]
    [InlineData("m202601t_w")]
    [InlineData("m202601t_w_w")]
    [InlineData("m202601teA!")]
    [InlineData("m202601teA\n")]
    [InlineData("m202601t\u00e9")]
    public void TryGetAuditCursor_InvalidForms_ReturnsFalse(string token)
    {
        Assert.False(ContinuationTokens.TryGetAuditCursor(token, out _));
    }

    [Fact]
    public void TryGetAuditCursor_OverMaxLength_ReturnsFalse()
    {
        var token = "m202601t" + new string('A', ContinuationTokens.MaxLength);

        Assert.False(ContinuationTokens.TryGetAuditCursor(token, out _));
    }

    [Fact]
    public void TryGetAuditCursor_RoundTripWithStorageToken_ReturnsSameCursor()
    {
        var token = ContinuationTokens.ForAuditCursor(new AuditCursor("202601", "next-page"));

        Assert.True(ContinuationTokens.TryGetAuditCursor(token, out var cursor));
        Assert.Equal("202601", cursor.Month);
        Assert.Equal("next-page", cursor.StorageToken);
    }

    [Fact]
    public void TryGetSecretAuditKey_PrefixMismatch_ReturnsFalse()
    {
        var secretId = Guid.NewGuid();
        var otherSecretId = Guid.NewGuid();
        var key = secretId.ToString("N") + "_0000000000000000001_" + Guid.NewGuid().ToString("N");

        Assert.True(ContinuationTokens.TryGetSecretAuditKey(key, secretId, out var accepted));
        Assert.Equal(key, accepted);
        Assert.False(ContinuationTokens.TryGetSecretAuditKey(key, otherSecretId, out _));
    }

    [Fact]
    public void TryGetSecretAuditKey_MalformedKey_ReturnsFalse()
    {
        var secretId = Guid.NewGuid();

        Assert.False(ContinuationTokens.TryGetSecretAuditKey(secretId.ToString("N") + "_short", secretId, out _));
    }
}
