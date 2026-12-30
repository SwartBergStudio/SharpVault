// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;

namespace SharpVault.UI.Shared.Components.Users;

public static class LockAtInput
{
    public const string Format = "yyyy-MM-dd HH:mm";

    public const string HelperText = "UTC, at least 5 minutes ahead";

    public const string InvalidText = "Enter the time as yyyy-MM-dd HH:mm in UTC.";

    public const string OutOfRangeText = "Choose a time at least 5 minutes ahead and at most 365 days ahead.";

    public static readonly TimeSpan MinimumLead = TimeSpan.FromMinutes(5);

    public static readonly TimeSpan MaximumLead = TimeSpan.FromDays(365);

    public static bool TryParse(string? text, out DateTimeOffset lockAt)
    {
        lockAt = default;
        if (text is null || !DateTime.TryParseExact(text, Format, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var utc))
        {
            return false;
        }

        lockAt = new DateTimeOffset(utc, TimeSpan.Zero);
        return true;
    }

    public static string? ProblemOf(string? text, DateTimeOffset now)
    {
        if (!TryParse(text, out var lockAt))
        {
            return InvalidText;
        }

        return lockAt < now + MinimumLead || lockAt > now + MaximumLead ? OutOfRangeText : null;
    }
}
