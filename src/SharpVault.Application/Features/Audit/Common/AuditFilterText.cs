// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Collections.Frozen;
using System.Globalization;
using SharpVault.Application.Common.Models;
using SharpVault.Domain.Audit;

namespace SharpVault.Application.Features.Audit.Common;

public static class AuditFilterText
{
    public const string DateFormat = "yyyy-MM-dd";

    private const string GuidFormat = "D";
    private const char EventTypeSeparator = ',';
    private const string FieldSeparator = ";";

    private static readonly FrozenDictionary<string, AuditEventType> EventTypesByName =
        Enum.GetValues<AuditEventType>().ToFrozenDictionary(eventType => eventType.ToString(), StringComparer.Ordinal);

    public static bool TryParseDate(string? value, out DateOnly date) =>
        DateOnly.TryParseExact(value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    public static bool TryParseUserId(string? value, out Guid userId) =>
        Guid.TryParseExact(value, GuidFormat, out userId) && userId != Guid.Empty;

    public static bool TryParseEventTypes(string? value, out IReadOnlyList<AuditEventType> eventTypes)
    {
        eventTypes = [];
        if (string.IsNullOrEmpty(value))
        {
            return true;
        }

        var names = value.Split(EventTypeSeparator).Distinct(StringComparer.Ordinal).ToList();
        if (names.Count > AuditLimits.MaxEventTypes)
        {
            return false;
        }

        var parsed = new List<AuditEventType>(names.Count);
        foreach (var name in names)
        {
            if (!EventTypesByName.TryGetValue(name, out var eventType))
            {
                return false;
            }

            parsed.Add(eventType);
        }

        eventTypes = parsed;
        return true;
    }

    public static Guid? ParseUserId(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        return TryParseUserId(value, out var userId) ? userId : throw new ArgumentException(AuditMessages.InvalidUserId);
    }

    public static AuditSearchCriteria ToCriteria(IAuditFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var from = ParseDate(filter.FromDate);
        var toExclusive = ParseDate(filter.ToDate).AddDays(1);

        return new AuditSearchCriteria(
            ToUtcStart(from),
            ToUtcStart(toExclusive),
            ParseUserId(filter.UserId),
            ParseEventTypes(filter.EventTypes));
    }

    public static string Describe(IAuditFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var userText = ParseUserId(filter.UserId)?.ToString(GuidFormat) ?? string.Empty;
        var typeText = string.Join(EventTypeSeparator, ParseEventTypes(filter.EventTypes).Select(eventType => eventType.ToString()));

        return string.Concat(
            "from=", FormatDate(ParseDate(filter.FromDate)),
            FieldSeparator, "to=", FormatDate(ParseDate(filter.ToDate)),
            FieldSeparator, "user=", userText,
            FieldSeparator, "types=", typeText);
    }

    public static bool IsMonthInRange(AuditSearchCriteria criteria, string month)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var firstMonth = criteria.FromInclusive.UtcDateTime.ToString("yyyyMM", CultureInfo.InvariantCulture);
        var lastMonth = criteria.ToExclusive.AddTicks(-1).UtcDateTime.ToString("yyyyMM", CultureInfo.InvariantCulture);
        return string.CompareOrdinal(month, firstMonth) >= 0 && string.CompareOrdinal(month, lastMonth) <= 0;
    }

    public static DateOnly ParseDate(string? value) =>
        TryParseDate(value, out var date) ? date : throw new ArgumentException(AuditMessages.InvalidDate);

    public static IReadOnlyList<AuditEventType> ParseEventTypes(string? value) =>
        TryParseEventTypes(value, out var eventTypes) ? eventTypes : throw new ArgumentException(AuditMessages.InvalidEventTypes);

    private static DateTimeOffset ToUtcStart(DateOnly date) => new(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    private static string FormatDate(DateOnly date) => date.ToString(DateFormat, CultureInfo.InvariantCulture);
}
