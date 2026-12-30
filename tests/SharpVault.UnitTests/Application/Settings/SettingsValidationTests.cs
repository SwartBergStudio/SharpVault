// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Linq;
using Microsoft.Extensions.Options;
using SharpVault.Application.Features.Settings.Commands;
using SharpVault.Application.Features.Settings.Common;

namespace SharpVault.UnitTests.Application.Settings;

[Trait("Category", "Security")]
public sealed class SettingsValidationTests
{
    private static readonly UpdateOrganisationSettingsCommandValidator Validator = new();

    public static TheoryData<string, int, bool> UpdateBoundRows()
    {
        var rows = new TheoryData<string, int, bool>();
        AddRows(rows, nameof(UpdateOrganisationSettingsCommand.OneTimeLinkMaxLifetimeMinutes), SettingsLimits.LinkMaxLifetimeMinutesMin, SettingsLimits.LinkMaxLifetimeMinutesMax);
        AddRows(rows, nameof(UpdateOrganisationSettingsCommand.TransferRequestLifetimeMinutes), SettingsLimits.TransferRequestLifetimeMinutesMin, SettingsLimits.TransferRequestLifetimeMinutesMax);
        AddRows(rows, nameof(UpdateOrganisationSettingsCommand.IdleLockTimeoutSeconds), SettingsLimits.IdleLockTimeoutSecondsMin, SettingsLimits.IdleLockTimeoutSecondsMax);
        AddRows(rows, nameof(UpdateOrganisationSettingsCommand.ClipboardClearSeconds), SettingsLimits.ClipboardClearSecondsMin, SettingsLimits.ClipboardClearSecondsMax);
        return rows;
    }

    public static TheoryData<string, TimeSpan, bool> TimeoutRows() => new()
    {
        { nameof(SessionTimeoutOptions.IdleLockTimeout), TimeSpan.FromSeconds(SettingsLimits.IdleLockTimeoutSecondsMin - 1), false },
        { nameof(SessionTimeoutOptions.IdleLockTimeout), TimeSpan.FromSeconds(SettingsLimits.IdleLockTimeoutSecondsMin), true },
        { nameof(SessionTimeoutOptions.IdleLockTimeout), TimeSpan.FromSeconds(SettingsLimits.IdleLockTimeoutSecondsMax), true },
        { nameof(SessionTimeoutOptions.IdleLockTimeout), TimeSpan.FromSeconds(SettingsLimits.IdleLockTimeoutSecondsMax + 1), false },
        { nameof(SessionTimeoutOptions.ClipboardClearDelay), TimeSpan.FromSeconds(SettingsLimits.ClipboardClearSecondsMin - 1), false },
        { nameof(SessionTimeoutOptions.ClipboardClearDelay), TimeSpan.FromSeconds(SettingsLimits.ClipboardClearSecondsMin), true },
        { nameof(SessionTimeoutOptions.ClipboardClearDelay), TimeSpan.FromSeconds(SettingsLimits.ClipboardClearSecondsMax), true },
        { nameof(SessionTimeoutOptions.ClipboardClearDelay), TimeSpan.FromSeconds(SettingsLimits.ClipboardClearSecondsMax + 1), false },
    };

    [Theory]
    [MemberData(nameof(UpdateBoundRows))]
    public void UpdateSettingsValidator_Rules(string field, int value, bool valid)
    {
        var command = ValidCommand() with
        {
            OneTimeLinkMaxLifetimeMinutes = field == nameof(UpdateOrganisationSettingsCommand.OneTimeLinkMaxLifetimeMinutes) ? value : SettingsLimits.LinkMaxLifetimeMinutesMin,
            TransferRequestLifetimeMinutes = field == nameof(UpdateOrganisationSettingsCommand.TransferRequestLifetimeMinutes) ? value : SettingsLimits.TransferRequestLifetimeMinutesMin,
            IdleLockTimeoutSeconds = field == nameof(UpdateOrganisationSettingsCommand.IdleLockTimeoutSeconds) ? value : SettingsLimits.IdleLockTimeoutSecondsMin,
            ClipboardClearSeconds = field == nameof(UpdateOrganisationSettingsCommand.ClipboardClearSeconds) ? value : SettingsLimits.ClipboardClearSecondsMin,
        };

        Assert.Equal(valid, !HasErrorFor(command, field));
    }

    [Theory]
    [InlineData("unsaved", true)]
    [InlineData("", false)]
    [InlineData("not-an-etag", false)]
    public void UpdateSettingsValidator_Rules_ConcurrencyToken(string token, bool valid)
    {
        var command = ValidCommand() with { ConcurrencyToken = token };

        Assert.Equal(valid, !HasErrorFor(command, nameof(UpdateOrganisationSettingsCommand.ConcurrencyToken)));
    }

    [Theory]
    [MemberData(nameof(TimeoutRows))]
    public void SessionTimeoutOptionsValidator_Rules(string field, TimeSpan value, bool valid)
    {
        var options = new SessionTimeoutOptions();
        if (field == nameof(SessionTimeoutOptions.IdleLockTimeout))
        {
            options.IdleLockTimeout = value;
        }
        else
        {
            options.ClipboardClearDelay = value;
        }

        var result = new SessionTimeoutOptionsValidator().Validate(Options.DefaultName, options);

        Assert.Equal(valid, result.Succeeded);
    }

    private static bool HasErrorFor(UpdateOrganisationSettingsCommand command, string field) =>
        Validator.Validate(command).Errors.Any(error => error.PropertyName == field);

    private static UpdateOrganisationSettingsCommand ValidCommand() => new(
        SettingsLimits.UnsavedToken,
        false,
        false,
        SettingsLimits.LinkMaxLifetimeMinutesMin,
        SettingsLimits.TransferRequestLifetimeMinutesMin,
        SettingsLimits.IdleLockTimeoutSecondsMin,
        SettingsLimits.ClipboardClearSecondsMin);

    private static void AddRows(TheoryData<string, int, bool> rows, string field, int min, int max)
    {
        rows.Add(field, min - 1, false);
        rows.Add(field, min, true);
        rows.Add(field, max, true);
        rows.Add(field, max + 1, false);
    }
}
