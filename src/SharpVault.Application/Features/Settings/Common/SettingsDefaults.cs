// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Features.OneTimeLinks.Common;
using SharpVault.Application.Features.Tenancy;
using SharpVault.Application.Features.Transfers.Common;

namespace SharpVault.Application.Features.Settings.Common;

public static class SettingsDefaults
{
    public static EffectiveSettings From(
        TenancyOptions tenancy,
        OneTimeLinkOptions oneTimeLinks,
        TransferOptions transfers,
        SessionTimeoutOptions sessionTimeouts) =>
        new(
            tenancy.AllowGuests,
            oneTimeLinks.Enabled,
            oneTimeLinks.MaxLifetime,
            transfers.RequestLifetime,
            sessionTimeouts.IdleLockTimeout,
            sessionTimeouts.ClipboardClearDelay);

    public static EffectiveSettings FailClosed(EffectiveSettings defaults)
    {
        ArgumentNullException.ThrowIfNull(defaults);

        return defaults with { AllowGuests = false, OneTimeLinksEnabled = false };
    }
}
