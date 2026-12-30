// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Features.Audit.Common;
using SharpVault.Domain.Audit;

namespace SharpVault.UnitTests.Application.Audit;

public sealed class AuditCsvWriterTests
{
    [Theory]
    [Trait("Category", "Security")]
    [InlineData("=HYPERLINK(\"x\")", "'=HYPERLINK(\"x\")")]
    [InlineData("+cmd|' /C calc'!A0", "'+cmd|' /C calc'!A0")]
    [InlineData("-2+3", "'-2+3")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("\tcalc", "'\tcalc")]
    [InlineData("\rcalc", "'\rcalc")]
    [InlineData("\ncalc", "'\ncalc")]
    [InlineData(" =calc", "' =calc")]
    [InlineData("plain text", "plain text")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Neutralise_FormulaPrefix_IsPrefixedWithQuote(string? value, string expected)
    {
        Assert.Equal(expected, AuditCsvWriter.Neutralise(value));
    }

    [Fact]
    [Trait("Category", "Security")]
    public void Write_QuoteCommaNewline_StaysOneQuotedField()
    {
        var entry = new AuditEntry
        {
            EventType = AuditEventType.SecretCreated,
            ActorId = Guid.NewGuid(),
            OccurredAt = new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.Zero),
            Reason = "a,\"b\"\r\nc",
        };

        var csv = AuditCsvWriter.Write([entry], new Dictionary<Guid, string>());

        Assert.StartsWith(AuditCsvWriter.Header + "\r\n", csv, StringComparison.Ordinal);
        Assert.Contains("\"a,\"\"b\"\"\r\nc\"", csv, StringComparison.Ordinal);
        Assert.EndsWith("\r\n", csv, StringComparison.Ordinal);
    }
}
