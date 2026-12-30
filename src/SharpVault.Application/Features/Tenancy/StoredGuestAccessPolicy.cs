// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Features.Settings.Common;

namespace SharpVault.Application.Features.Tenancy;

public sealed class StoredGuestAccessPolicy(ISettingsProvider settings) : IGuestAccessPolicy
{
    public async ValueTask<bool> AreGuestsAllowedAsync(CancellationToken cancellationToken)
    {
        var current = await settings.GetAsync(cancellationToken);
        return current.AllowGuests;
    }
}
