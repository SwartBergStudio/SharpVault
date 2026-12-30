// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Common.Models;
using SharpVault.Domain.Settings;
using SharpVault.Dtos.Settings;

namespace SharpVault.Application.Features.Settings.Common;

public static class SettingsDtoFactory
{
    public static OrganisationSettingsDto Create(EffectiveSettings settings, Versioned<OrganisationSettings>? stored, bool linksAvailable)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var row = stored?.Value;
        return new OrganisationSettingsDto
        {
            AllowGuests = settings.AllowGuests,
            OneTimeLinksEnabled = settings.OneTimeLinksEnabled,
            OneTimeLinksAvailable = linksAvailable,
            OneTimeLinkMaxLifetimeMinutes = (int)settings.OneTimeLinkMaxLifetime.TotalMinutes,
            TransferRequestLifetimeMinutes = (int)settings.TransferRequestLifetime.TotalMinutes,
            IdleLockTimeoutSeconds = (int)settings.IdleLockTimeout.TotalSeconds,
            ClipboardClearSeconds = (int)settings.ClipboardClearDelay.TotalSeconds,
            UpdatedAt = row?.UpdatedAt,
            UpdatedBy = row?.UpdatedBy,
            ConcurrencyToken = stored?.ETag ?? SettingsLimits.UnsavedToken,
        };
    }

    public static int? WholeSeconds(TimeSpan? value) => value is null ? null : (int)value.Value.TotalSeconds;
}
