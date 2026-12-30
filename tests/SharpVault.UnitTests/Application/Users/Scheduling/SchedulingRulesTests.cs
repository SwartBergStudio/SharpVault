// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using NSubstitute;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.Users.Access;
using SharpVault.Application.Features.Users.Common;
using SharpVault.Application.Features.Users.Scheduling;
using SharpVault.Domain.Users;
using SharpVault.Infrastructure.Users;

namespace SharpVault.UnitTests.Application.Users.Scheduling;

public sealed class SchedulingRulesTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 4, 8, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(UserStatus.Active, null, false)]
    [InlineData(UserStatus.Active, 1, false)]
    [InlineData(UserStatus.Active, 0, true)]
    [InlineData(UserStatus.Active, -1, true)]
    [InlineData(UserStatus.Locked, null, true)]
    public void UserLockRules_Rows(UserStatus status, int? minutesFromNow, bool locked)
    {
        var scheduledLockAt = minutesFromNow is { } minutes ? Now.AddMinutes(minutes) : (DateTimeOffset?)null;

        Assert.Equal(locked, UserLockRules.IsLockedAt(status, scheduledLockAt, Now));
    }

    [Fact]
    public void LockScheduleText_Format_WritesTheTimeInUtc()
    {
        var lockAt = new DateTimeOffset(2027, 1, 31, 19, 0, 0, TimeSpan.FromHours(2));

        Assert.Equal("Scheduled for 2027-01-31 17:00 UTC: Last day", LockScheduleText.Scheduled(lockAt, "Last day"));
    }

    [Theory]
    [InlineData(30, 60, 120, true)]
    [InlineData(-1, 60, 120, false)]
    [InlineData(30, 60, 60, false)]
    [InlineData(30, 9, 120, false)]
    public void ScheduledLockOptionsValidator_Rules(int initialDelaySeconds, int intervalSeconds, int leaseSeconds, bool valid)
    {
        var options = new ScheduledLockOptions
        {
            InitialDelay = TimeSpan.FromSeconds(initialDelaySeconds),
            Interval = TimeSpan.FromSeconds(intervalSeconds),
            LeaseDuration = TimeSpan.FromSeconds(leaseSeconds),
        };

        Assert.Equal(valid, new ScheduledLockOptionsValidator().Validate(null, options).Succeeded);
    }

    [Fact]
    public void LockScheduleKeys_RowKeySortsByTime_AndDueBoundIncludesTheSecond()
    {
        var earlierLock = Now;
        var laterLock = Now.AddMinutes(5);
        var earlierRow = LockScheduleKeys.RowKey(earlierLock, Guid.NewGuid(), Guid.NewGuid());
        var laterRow = LockScheduleKeys.RowKey(laterLock, Guid.Empty, Guid.Empty);

        Assert.True(string.CompareOrdinal(earlierRow, laterRow) < 0);
        Assert.True(string.CompareOrdinal(earlierRow, LockScheduleKeys.DueUpperBound(Now)) < 0);
        Assert.True(string.CompareOrdinal(laterRow, LockScheduleKeys.DueUpperBound(Now)) > 0);
    }

    [Fact]
    public async Task UserStatusWriter_StatusChange_ClearsSchedule()
    {
        var users = Substitute.For<IUserStore>();
        var cache = Substitute.For<IUserAccessCache>();
        var userId = Guid.NewGuid();
        var scheduled = new User
        {
            Id = userId,
            DisplayName = "Alice",
            Status = UserStatus.Active,
            ScheduledLockId = Guid.NewGuid(),
            ScheduledLockAt = Now.AddDays(1),
        };
        users.GetAsync(userId, Arg.Any<CancellationToken>()).Returns(new Versioned<User>(scheduled, "etag"));
        User? written = null;
        users.ReplaceAsync(Arg.Do<User>(user => written = user), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(StoreWriteResult.Written);

        var result = await new UserStatusWriter(users, cache, TimeProvider.System).SetStatusAsync(
            userId,
            UserStatus.Locked,
            UserAdminMessages.AlreadyLocked,
            TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.NotNull(written);
        Assert.Equal(UserStatus.Locked, written.Status);
        Assert.Null(written.ScheduledLockId);
        Assert.Null(written.ScheduledLockAt);
    }

    [Theory]
    [InlineData(59, false)]
    [InlineData(60, true)]
    [InlineData(24 * 60 * 60, true)]
    [InlineData(24 * 60 * 60 + 1, false)]
    public void UserAccessOptionsValidator_DeniedAuditInterval(int seconds, bool valid)
    {
        var options = new UserAccessOptions { DeniedAuditInterval = TimeSpan.FromSeconds(seconds) };

        Assert.Equal(valid, new UserAccessOptionsValidator().Validate(null, options).Succeeded);
    }
}
