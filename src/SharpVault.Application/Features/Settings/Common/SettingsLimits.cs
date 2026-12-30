// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Application.Features.Settings.Common;

public static class SettingsLimits
{
    public const int LinkMaxLifetimeMinutesMin = 60;

    public const int LinkMaxLifetimeMinutesMax = 10080;

    public const int TransferRequestLifetimeMinutesMin = 1;

    public const int TransferRequestLifetimeMinutesMax = 129600;

    public const int IdleLockTimeoutSecondsMin = 60;

    public const int IdleLockTimeoutSecondsMax = 28800;

    public const int ClipboardClearSecondsMin = 10;

    public const int ClipboardClearSecondsMax = 300;

    public const string UnsavedToken = "unsaved";

    public static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(15);

    public static readonly TimeSpan FailureCacheTtl = TimeSpan.FromSeconds(5);

    public static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(5);
}
