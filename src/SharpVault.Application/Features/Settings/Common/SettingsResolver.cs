// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Logging;
using SharpVault.Domain.Settings;

namespace SharpVault.Application.Features.Settings.Common;

public static partial class SettingsResolver
{
    public static EffectiveSettings Resolve(OrganisationSettings? stored, EffectiveSettings defaults, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(logger);

        var linkMinutes = AcceptInRange(
            stored?.OneTimeLinkMaxLifetimeMinutes,
            SettingsLimits.LinkMaxLifetimeMinutesMin,
            SettingsLimits.LinkMaxLifetimeMinutesMax,
            nameof(OrganisationSettings.OneTimeLinkMaxLifetimeMinutes),
            logger);
        var transferMinutes = AcceptInRange(
            stored?.TransferRequestLifetimeMinutes,
            SettingsLimits.TransferRequestLifetimeMinutesMin,
            SettingsLimits.TransferRequestLifetimeMinutesMax,
            nameof(OrganisationSettings.TransferRequestLifetimeMinutes),
            logger);
        var idleSeconds = AcceptInRange(
            stored?.IdleLockTimeoutSeconds,
            SettingsLimits.IdleLockTimeoutSecondsMin,
            SettingsLimits.IdleLockTimeoutSecondsMax,
            nameof(OrganisationSettings.IdleLockTimeoutSeconds),
            logger);
        var clipboardSeconds = AcceptInRange(
            stored?.ClipboardClearSeconds,
            SettingsLimits.ClipboardClearSecondsMin,
            SettingsLimits.ClipboardClearSecondsMax,
            nameof(OrganisationSettings.ClipboardClearSeconds),
            logger);

        var storedIdle = idleSeconds is null ? (TimeSpan?)null : TimeSpan.FromSeconds(idleSeconds.Value);
        var storedClipboard = clipboardSeconds is null ? (TimeSpan?)null : TimeSpan.FromSeconds(clipboardSeconds.Value);

        return new EffectiveSettings(
            stored?.AllowGuests ?? defaults.AllowGuests,
            stored?.OneTimeLinksEnabled ?? defaults.OneTimeLinksEnabled,
            linkMinutes is null ? defaults.OneTimeLinkMaxLifetime : TimeSpan.FromMinutes(linkMinutes.Value),
            transferMinutes is null ? defaults.TransferRequestLifetime : TimeSpan.FromMinutes(transferMinutes.Value),
            storedIdle ?? defaults.IdleLockTimeout,
            storedClipboard ?? defaults.ClipboardClearDelay,
            storedIdle,
            storedClipboard);
    }

    private static int? AcceptInRange(int? value, int min, int max, string fieldName, ILogger logger)
    {
        if (value is null)
        {
            return null;
        }

        if (value.Value >= min && value.Value <= max)
        {
            return value;
        }

        LogFieldOutOfRange(logger, fieldName);
        return null;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Stored organisation setting {FieldName} is outside its allowed range, so the configured default is used")]
    private static partial void LogFieldOutOfRange(ILogger logger, string fieldName);
}
