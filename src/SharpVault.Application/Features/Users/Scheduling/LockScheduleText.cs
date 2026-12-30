// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;

namespace SharpVault.Application.Features.Users.Scheduling;

public static class LockScheduleText
{
    private const string TimeFormat = "yyyy-MM-dd HH:mm";

    public static string Scheduled(DateTimeOffset lockAt, string reason) =>
        $"Scheduled for {FormatUtc(lockAt)} UTC: {reason}";

    public static string Cancelled(DateTimeOffset lockAt, string reason) =>
        $"Cancelled the lock scheduled for {FormatUtc(lockAt)} UTC: {reason}";

    public static string Applied(DateTimeOffset lockAt, string reason) =>
        $"Applied the lock scheduled for {FormatUtc(lockAt)} UTC: {reason}";

    public static string NotApplied(DateTimeOffset lockAt, string reason) =>
        $"Not applied: last active administrator. The lock scheduled for {FormatUtc(lockAt)} UTC was cleared: {reason}";

    private static string FormatUtc(DateTimeOffset lockAt) =>
        lockAt.ToUniversalTime().ToString(TimeFormat, CultureInfo.InvariantCulture);
}
