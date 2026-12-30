// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Logging.Abstractions;
using SharpVault.Application.Features.Settings.Common;
using SharpVault.Domain.Settings;
using SharpVault.UnitTests.Support;

namespace SharpVault.UnitTests.Application.Settings;

[Trait("Category", "Security")]
public sealed class SettingsResolverTests
{
    private static readonly EffectiveSettings Defaults = StubSettingsProvider.DefaultSettings;

    public static TheoryData<string, int> OutOfRangeValues() => new()
    {
        { nameof(OrganisationSettings.IdleLockTimeoutSeconds), SettingsLimits.IdleLockTimeoutSecondsMin - 1 },
        { nameof(OrganisationSettings.IdleLockTimeoutSeconds), SettingsLimits.IdleLockTimeoutSecondsMax + 1 },
        { nameof(OrganisationSettings.ClipboardClearSeconds), SettingsLimits.ClipboardClearSecondsMin - 1 },
        { nameof(OrganisationSettings.ClipboardClearSeconds), SettingsLimits.ClipboardClearSecondsMax + 1 },
        { nameof(OrganisationSettings.OneTimeLinkMaxLifetimeMinutes), SettingsLimits.LinkMaxLifetimeMinutesMin - 1 },
        { nameof(OrganisationSettings.OneTimeLinkMaxLifetimeMinutes), SettingsLimits.LinkMaxLifetimeMinutesMax + 1 },
        { nameof(OrganisationSettings.TransferRequestLifetimeMinutes), SettingsLimits.TransferRequestLifetimeMinutesMin - 1 },
        { nameof(OrganisationSettings.TransferRequestLifetimeMinutes), SettingsLimits.TransferRequestLifetimeMinutesMax + 1 },
    };

    [Fact]
    public void Resolver_NoRow_ReturnsConfigDefaults()
    {
        var result = SettingsResolver.Resolve(null, Defaults, NullLogger.Instance);

        Assert.Equal(Defaults, result);
    }

    [Theory]
    [MemberData(nameof(OutOfRangeValues))]
    public void Resolver_OutOfRangeField_UsesDefault(string field, int value)
    {
        var logger = new RecordingLogger<SettingsResolverTests>();
        var stored = new OrganisationSettings();
        typeof(OrganisationSettings).GetProperty(field)!.SetValue(stored, value);

        var result = SettingsResolver.Resolve(stored, Defaults, logger);

        Assert.Equal(Defaults, result);
        var record = Assert.Single(logger.Records);
        Assert.Contains(field, record.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(value.ToString(System.Globalization.CultureInfo.InvariantCulture), record.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Resolver_StoredBoundaryValues_AreAccepted()
    {
        var stored = new OrganisationSettings
        {
            IdleLockTimeoutSeconds = SettingsLimits.IdleLockTimeoutSecondsMin,
            ClipboardClearSeconds = SettingsLimits.ClipboardClearSecondsMax,
        };

        var result = SettingsResolver.Resolve(stored, Defaults, NullLogger.Instance);

        Assert.Equal(TimeSpan.FromSeconds(SettingsLimits.IdleLockTimeoutSecondsMin), result.IdleLockTimeout);
        Assert.Equal(TimeSpan.FromSeconds(SettingsLimits.ClipboardClearSecondsMax), result.ClipboardClearDelay);
    }
}
