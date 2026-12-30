// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Application.Features.Settings.Common;

public sealed record EffectiveSettings(
    bool AllowGuests,
    bool OneTimeLinksEnabled,
    TimeSpan OneTimeLinkMaxLifetime,
    TimeSpan TransferRequestLifetime,
    TimeSpan IdleLockTimeout,
    TimeSpan ClipboardClearDelay,
    TimeSpan? StoredIdleLockTimeout = null,
    TimeSpan? StoredClipboardClearDelay = null);
