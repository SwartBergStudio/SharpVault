// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Features.Settings.Common;

namespace SharpVault.Application.Common.Interfaces;

public interface ISettingsProvider
{
    ValueTask<EffectiveSettings> GetAsync(CancellationToken cancellationToken);

    void Publish(EffectiveSettings settings);

    void Invalidate();
}
