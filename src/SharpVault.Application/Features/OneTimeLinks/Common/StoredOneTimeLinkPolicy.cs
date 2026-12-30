// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Features.Settings.Common;

namespace SharpVault.Application.Features.OneTimeLinks.Common;

public sealed class StoredOneTimeLinkPolicy(ISettingsProvider settings, IOneTimeLinkAvailability availability) : IOneTimeLinkPolicy
{
    public async ValueTask<OneTimeLinkSettings> GetAsync(CancellationToken cancellationToken)
    {
        var current = await settings.GetAsync(cancellationToken);
        return new OneTimeLinkSettings(current.OneTimeLinksEnabled && availability.IsAvailable, current.OneTimeLinkMaxLifetime);
    }
}
