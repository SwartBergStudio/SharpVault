// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;

namespace SharpVault.Infrastructure.Audit;

public static class AuditKeys
{
    private const string PartitionFormat = "yyyyMM";
    private const string InvertedTicksFormat = "D19";

    public static string PartitionKey(DateTimeOffset occurredAt) =>
        occurredAt.UtcDateTime.ToString(PartitionFormat, CultureInfo.InvariantCulture);

    public static string RowKey(DateTimeOffset occurredAt, Guid id) =>
        (DateTime.MaxValue.Ticks - occurredAt.UtcTicks).ToString(InvertedTicksFormat, CultureInfo.InvariantCulture)
        + "_"
        + id.ToString("N");

    public static string RowKeyFloor(DateTimeOffset toExclusive) => InvertedBound(toExclusive.UtcTicks);

    public static string RowKeyCeiling(DateTimeOffset fromInclusive) => InvertedBound(fromInclusive.UtcTicks);

    public static IReadOnlyList<string> MonthsNewestFirst(DateTimeOffset fromInclusive, DateTimeOffset toExclusive)
    {
        var oldest = StartOfMonth(fromInclusive.UtcDateTime);
        var newest = StartOfMonth(toExclusive.UtcDateTime.AddTicks(-1));
        var months = new List<string>();
        for (var month = newest; month >= oldest; month = month.AddMonths(-1))
        {
            months.Add(month.ToString(PartitionFormat, CultureInfo.InvariantCulture));
        }

        return months;
    }

    private static string InvertedBound(long ticks) =>
        (DateTime.MaxValue.Ticks - ticks + 1).ToString(InvertedTicksFormat, CultureInfo.InvariantCulture);

    private static DateTime StartOfMonth(DateTime value) =>
        new(value.Year, value.Month, 1, 0, 0, 0, DateTimeKind.Utc);
}
