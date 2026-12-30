// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using SharpVault.Application.Features.OneTimeLinks.Common;
using SharpVault.Application.Features.Tenancy;
using SharpVault.Application.Features.Transfers.Common;

namespace SharpVault.Application.Features.Settings.Common;

public sealed class ConfiguredSettingsDefaults(
    IOptionsMonitor<TenancyOptions> tenancy,
    IOptionsMonitor<OneTimeLinkOptions> oneTimeLinks,
    IOptionsMonitor<TransferOptions> transfers,
    IOptionsMonitor<SessionTimeoutOptions> sessionTimeouts)
{
    public EffectiveSettings Current() =>
        SettingsDefaults.From(tenancy.CurrentValue, oneTimeLinks.CurrentValue, transfers.CurrentValue, sessionTimeouts.CurrentValue);
}
