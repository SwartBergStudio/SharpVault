// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using SharpVault.Dtos.Settings;

namespace SharpVault.Application.Features.Settings.Common;

public static class SettingsChangeText
{
    private const string NumberFormat = "0.########";
    private const string ChangeSeparator = "; ";

    public static string Describe(EffectiveSettings before, EffectiveSettings after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        var changes = new List<string>(6);
        AddIfChanged(changes, nameof(OrganisationSettingsDto.AllowGuests), Text(before.AllowGuests), Text(after.AllowGuests));
        AddIfChanged(changes, nameof(OrganisationSettingsDto.OneTimeLinksEnabled), Text(before.OneTimeLinksEnabled), Text(after.OneTimeLinksEnabled));
        AddIfChanged(changes, nameof(OrganisationSettingsDto.OneTimeLinkMaxLifetimeMinutes), Minutes(before.OneTimeLinkMaxLifetime), Minutes(after.OneTimeLinkMaxLifetime));
        AddIfChanged(changes, nameof(OrganisationSettingsDto.TransferRequestLifetimeMinutes), Minutes(before.TransferRequestLifetime), Minutes(after.TransferRequestLifetime));
        AddIfChanged(changes, nameof(OrganisationSettingsDto.IdleLockTimeoutSeconds), Seconds(before.IdleLockTimeout), Seconds(after.IdleLockTimeout));
        AddIfChanged(changes, nameof(OrganisationSettingsDto.ClipboardClearSeconds), Seconds(before.ClipboardClearDelay), Seconds(after.ClipboardClearDelay));

        return string.Join(ChangeSeparator, changes);
    }

    private static void AddIfChanged(List<string> changes, string name, string before, string after)
    {
        if (!string.Equals(before, after, StringComparison.Ordinal))
        {
            changes.Add(string.Format(CultureInfo.InvariantCulture, "{0}: {1} -> {2}", name, before, after));
        }
    }

    private static string Text(bool value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Minutes(TimeSpan value) => value.TotalMinutes.ToString(NumberFormat, CultureInfo.InvariantCulture);

    private static string Seconds(TimeSpan value) => value.TotalSeconds.ToString(NumberFormat, CultureInfo.InvariantCulture);
}
