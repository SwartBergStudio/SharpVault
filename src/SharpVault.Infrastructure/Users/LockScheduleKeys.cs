// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;

namespace SharpVault.Infrastructure.Users;

public static class LockScheduleKeys
{
    public const string PartitionKey = "due";

    private const string TicksFormat = "D19";
    private const string UserIdFormat = "D";
    private const string ScheduleIdFormat = "N";
    private const char Separator = '_';

    public static string RowKey(DateTimeOffset lockAt, Guid userId, Guid scheduleId) =>
        string.Concat(
            TicksText(lockAt.UtcTicks),
            Separator,
            userId.ToString(UserIdFormat, CultureInfo.InvariantCulture),
            Separator,
            scheduleId.ToString(ScheduleIdFormat, CultureInfo.InvariantCulture));

    public static string DueUpperBound(DateTimeOffset now) => TicksText(now.UtcTicks + 1);

    private static string TicksText(long ticks) => ticks.ToString(TicksFormat, CultureInfo.InvariantCulture);
}
