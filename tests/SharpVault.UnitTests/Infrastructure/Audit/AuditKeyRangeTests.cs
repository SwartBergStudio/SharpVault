// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Infrastructure.Audit;

namespace SharpVault.UnitTests.Infrastructure.Audit;

public sealed class AuditKeyRangeTests
{
    private static readonly DateTimeOffset From = new(2026, 1, 10, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ToExclusive = new(2026, 1, 20, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AuditKeys_RowKeyBounds_EntryAtFromIncludedEntryAtToExcluded()
    {
        var floor = AuditKeys.RowKeyFloor(ToExclusive);
        var ceiling = AuditKeys.RowKeyCeiling(From);

        bool InRange(DateTimeOffset occurredAt)
        {
            var rowKey = AuditKeys.RowKey(occurredAt, Guid.NewGuid());
            return string.CompareOrdinal(rowKey, floor) >= 0 && string.CompareOrdinal(rowKey, ceiling) < 0;
        }

        Assert.True(InRange(From));
        Assert.True(InRange(ToExclusive.AddTicks(-1)));
        Assert.False(InRange(From.AddTicks(-1)));
        Assert.False(InRange(ToExclusive));
    }

    [Fact]
    public void MonthsNewestFirst_AcrossYearEnd_ReturnsNewestFirst()
    {
        var months = AuditKeys.MonthsNewestFirst(
            new DateTimeOffset(2025, 11, 15, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal(["202601", "202512", "202511"], months);
    }

    [Fact]
    public void MonthsNewestFirst_ToExclusiveAtMonthStart_ExcludesThatMonth()
    {
        var months = AuditKeys.MonthsNewestFirst(From, new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal(["202601"], months);
    }
}
