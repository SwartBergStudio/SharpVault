// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;

namespace SharpVault.UI.Shared.Components.Audit;

public static class AuditDateInput
{
    public const string Format = "yyyy-MM-dd";
    public const string HelpText = "yyyy-MM-dd, UTC";
    public const int MaxRangeDays = 91;
    public const int DefaultLookbackDays = 6;
    public const string FormatErrorText = "Enter a date as yyyy-MM-dd, for example 2026-12-01.";
    public const string LimitErrorText = "Dates must be between 2000-01-01 and 2099-12-31.";
    public const string OrderErrorText = "The start date must be on or before the end date.";
    public const string RangeErrorText = "Choose a range of 92 days or fewer.";

    private static readonly DateOnly Earliest = new(2000, 1, 1);
    private static readonly DateOnly Latest = new(2099, 12, 31);

    public static string Text(DateOnly date) => date.ToString(Format, CultureInfo.InvariantCulture);

    public static AuditDateCheck Check(string? fromText, string? toText)
    {
        var fromError = FieldError(fromText, out var from);
        var toError = FieldError(toText, out var to);
        if (fromError is not null || toError is not null)
        {
            return new AuditDateCheck(from, to, fromError, toError);
        }

        if (from > to)
        {
            return new AuditDateCheck(from, to, null, OrderErrorText);
        }

        return to.DayNumber - from.DayNumber > MaxRangeDays
            ? new AuditDateCheck(from, to, null, RangeErrorText)
            : new AuditDateCheck(from, to, null, null);
    }

    private static string? FieldError(string? text, out DateOnly date)
    {
        if (!DateOnly.TryParseExact(text, Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
        {
            return FormatErrorText;
        }

        return date < Earliest || date > Latest ? LimitErrorText : null;
    }
}
