// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Features.Settings.Common;

namespace SharpVault.UnitTests.Support;

internal sealed class StubSettingsProvider(EffectiveSettings settings) : ISettingsProvider
{
    public static EffectiveSettings DefaultSettings { get; } = new(
        false,
        false,
        TimeSpan.FromDays(7),
        TimeSpan.FromDays(7),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromSeconds(30));

    public ValueTask<EffectiveSettings> GetAsync(CancellationToken cancellationToken) => ValueTask.FromResult(settings);

    public void Publish(EffectiveSettings value)
    {
    }

    public void Invalidate()
    {
    }
}
