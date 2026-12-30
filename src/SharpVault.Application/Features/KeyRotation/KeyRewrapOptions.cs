// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Application.Features.KeyRotation;

public sealed class KeyRewrapOptions
{
    public const string SectionName = "KeyRewrap";

    public bool Enabled { get; set; } = true;

    public TimeSpan InitialDelay { get; set; } = TimeSpan.FromMinutes(5);

    public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromMinutes(5);

    public int MaxKeysPerRun { get; set; } = 1000;

    public TimeSpan RecheckInterval { get; set; } = TimeSpan.FromHours(24);
}
