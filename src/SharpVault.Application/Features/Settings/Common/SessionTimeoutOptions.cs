// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Application.Features.Settings.Common;

public sealed class SessionTimeoutOptions
{
    public const string SectionName = "SessionTimeouts";

    public TimeSpan IdleLockTimeout { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan ClipboardClearDelay { get; set; } = TimeSpan.FromSeconds(30);
}
