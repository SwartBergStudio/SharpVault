// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Features.Audit.Commands;
using SharpVault.Application.Features.Audit.Common;

namespace SharpVault.UnitTests.Application.Audit;

public sealed class AuditFilterValidatorTests
{
    private static readonly AuditFilterValidator<ExportAuditLogCommand> Validator = new();

    [Theory]
    [InlineData("2026-01-01", "2026-01-31", null, null, true)]
    [InlineData("2026-01-01", "2026-04-02", null, null, true)]
    [InlineData("2000-01-01", "2000-01-01", null, null, true)]
    [InlineData("2026/01/01", "2026-01-31", null, null, false)]
    [InlineData("2026-01-31", "2026-01-01", null, null, false)]
    [InlineData("2026-01-01", "2026-04-03", null, null, false)]
    [InlineData("1999-12-31", "2000-01-01", null, null, false)]
    [InlineData("2026-01-01", "2026-01-31", "not-a-guid", null, false)]
    [InlineData("2026-01-01", "2026-01-31", "00000000-0000-0000-0000-000000000000", null, false)]
    [InlineData("2026-01-01", "2026-01-31", "3f2504e0-4f89-41d3-9a0c-0305e82c3301", null, true)]
    [InlineData("2026-01-01", "2026-01-31", null, "5", false)]
    [InlineData("2026-01-01", "2026-01-31", null, "NoSuchEvent", false)]
    [InlineData("2026-01-01", "2026-01-31", null, "SignIn,SecretCreated,SecretUpdated,SecretMoved,SecretDeleted,SecretRestored", false)]
    [InlineData("2026-01-01", "2026-01-31", null, "SecretCreated,SecretCreated", true)]
    public void AuditFilterValidator_Rules(string from, string to, string? userId, string? eventTypes, bool expectValid)
    {
        var command = new ExportAuditLogCommand(from, to, userId, eventTypes);

        Assert.Equal(expectValid, Validator.Validate(command).IsValid);
    }
}
