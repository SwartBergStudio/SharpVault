// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.UI.Shared.Services.Clipboard;

public sealed class VaultUiSettings(TimeSpan clipboardClearDelay, TimeSpan revealAutoHideDelay)
{
    public static readonly TimeSpan MinimumClipboardClearDelay = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan MaximumClipboardClearDelay = TimeSpan.FromSeconds(300);

    public TimeSpan ClipboardClearDelay { get; private set; } = clipboardClearDelay;

    public TimeSpan RevealAutoHideDelay { get; } = revealAutoHideDelay;

    public static VaultUiSettings Default => new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));

    public bool ApplyClipboardClearDelay(TimeSpan delay)
    {
        if (delay < MinimumClipboardClearDelay || delay > MaximumClipboardClearDelay)
        {
            return false;
        }

        ClipboardClearDelay = delay;
        return true;
    }
}
