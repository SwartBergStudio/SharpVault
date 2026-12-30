// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.UI.Shared.Services.Clipboard;
using SharpVault.UI.Shared.Services.Idle;

namespace SharpVault.UI.Shared.Components.Settings;

public static class OrganisationSettingsRules
{
    public const int MinimumLinkMaxLifetimeMinutes = 60;
    public const int MaximumLinkMaxLifetimeMinutes = 10080;
    public const int MinimumTransferRequestLifetimeMinutes = 1;
    public const int MaximumTransferRequestLifetimeMinutes = 129600;

    public static readonly SettingsNumber LinkMaxLifetime = new(
        "One-time link maximum lifetime (minutes)",
        MinimumLinkMaxLifetimeMinutes,
        MaximumLinkMaxLifetimeMinutes);

    public static readonly SettingsNumber TransferRequestLifetime = new(
        "Transfer request expiry (minutes)",
        MinimumTransferRequestLifetimeMinutes,
        MaximumTransferRequestLifetimeMinutes);

    public static readonly SettingsNumber IdleLockTimeout = new(
        "Idle lock timeout (seconds)",
        (int)IdleLockOptions.MinimumTimeout.TotalSeconds,
        (int)IdleLockOptions.MaximumTimeout.TotalSeconds);

    public static readonly SettingsNumber ClipboardClearDelay = new(
        "Clipboard clear delay (seconds)",
        (int)VaultUiSettings.MinimumClipboardClearDelay.TotalSeconds,
        (int)VaultUiSettings.MaximumClipboardClearDelay.TotalSeconds);
}
