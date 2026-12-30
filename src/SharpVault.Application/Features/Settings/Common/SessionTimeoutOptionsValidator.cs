// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;

namespace SharpVault.Application.Features.Settings.Common;

public sealed class SessionTimeoutOptionsValidator : IValidateOptions<SessionTimeoutOptions>
{
    private static readonly CompositeFormat RangeMessage = CompositeFormat.Parse(SettingsMessages.FieldRangeFormat);
    private static readonly TimeSpan MinIdleLockTimeout = TimeSpan.FromSeconds(SettingsLimits.IdleLockTimeoutSecondsMin);
    private static readonly TimeSpan MaxIdleLockTimeout = TimeSpan.FromSeconds(SettingsLimits.IdleLockTimeoutSecondsMax);
    private static readonly TimeSpan MinClipboardClearDelay = TimeSpan.FromSeconds(SettingsLimits.ClipboardClearSecondsMin);
    private static readonly TimeSpan MaxClipboardClearDelay = TimeSpan.FromSeconds(SettingsLimits.ClipboardClearSecondsMax);

    public ValidateOptionsResult Validate(string? name, SessionTimeoutOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();
        Require(options.IdleLockTimeout, MinIdleLockTimeout, MaxIdleLockTimeout, nameof(options.IdleLockTimeout), failures);
        Require(options.ClipboardClearDelay, MinClipboardClearDelay, MaxClipboardClearDelay, nameof(options.ClipboardClearDelay), failures);

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void Require(TimeSpan value, TimeSpan min, TimeSpan max, string key, List<string> failures)
    {
        if (value < min || value > max)
        {
            failures.Add(string.Format(CultureInfo.InvariantCulture, RangeMessage, $"{SessionTimeoutOptions.SectionName}:{key}", min, max));
        }
    }
}
