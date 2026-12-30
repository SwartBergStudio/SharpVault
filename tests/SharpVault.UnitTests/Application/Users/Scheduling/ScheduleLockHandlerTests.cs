// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.Users.Commands;
using SharpVault.Application.Features.Users.Common;
using SharpVault.Domain.Audit;
using SharpVault.Domain.Users;
using SharpVault.UnitTests.Support;
using SharpVault.UnitTests.Support.Vault;

namespace SharpVault.UnitTests.Application.Users.Scheduling;

[Trait("Category", "Security")]
[Collection(MapsterGlobalSettings.Name)]
public sealed class ScheduleLockHandlerTests
{
    private const string Reason = "Left the company on Friday";
    private static readonly DateTimeOffset Now = new(2027, 1, 4, 8, 0, 0, TimeSpan.Zero);

    private readonly IUserStore _users = Substitute.For<IUserStore>();
    private readonly IUserAccessCache _cache = Substitute.For<IUserAccessCache>();
    private readonly ILockScheduleStore _schedules = Substitute.For<ILockScheduleStore>();
    private readonly RecordingAuditLog _auditLog = new();
    private readonly FakeTimeProvider _time = new(Now);
    private readonly StubCurrentUser _admin = new(Guid.NewGuid(), isAdmin: true);
    private readonly User _target = NewUser(Guid.NewGuid(), isAdmin: false);

    public ScheduleLockHandlerTests()
    {
        GlobalMapping.EnsureApplicationMappings();
        _users.GetAsync(_admin.UserId, Arg.Any<CancellationToken>())
            .Returns(_ => Stored(NewUser(_admin.UserId, isAdmin: true)));
        _users.GetAsync(_target.Id, Arg.Any<CancellationToken>()).Returns(_ => Stored(Copy(_target)));
        _schedules.AddAsync(Arg.Any<LockSchedule>(), Arg.Any<CancellationToken>()).Returns(StoreWriteResult.Written);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(299, false)]
    [InlineData(300, true)]
    [InlineData(365L * 24 * 60 * 60, true)]
    [InlineData(365L * 24 * 60 * 60 + 60, false)]
    public async Task ScheduleLockHandler_LockAtBounds(long leadSeconds, bool accepted)
    {
        var result = await ScheduleHandler().Handle(
            new ScheduleLockCommand(_target.Id, ReasonCategory.LeftCompany, Reason, Now.AddSeconds(leadSeconds)),
            Token);

        Assert.Equal(accepted, result.IsSuccess);
        if (!accepted)
        {
            Assert.Equal(UserAdminMessages.LockTimeOutOfRange, result.Error);
            await _schedules.DidNotReceive().AddAsync(Arg.Any<LockSchedule>(), Arg.Any<CancellationToken>());
        }
    }

    [Fact]
    public async Task ScheduleLock_SecondsGiven_FlooredToMinute()
    {
        var result = await ScheduleHandler().Handle(
            new ScheduleLockCommand(_target.Id, ReasonCategory.LeftCompany, Reason, Now.AddMinutes(6).AddSeconds(30)),
            Token);

        Assert.True(result.IsSuccess);
        await _schedules.Received(1).AddAsync(
            Arg.Is<LockSchedule>(schedule => schedule.LockAt == Now.AddMinutes(6)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ScheduleLock_Self_Returns400AndWritesNothing()
    {
        var result = await ScheduleHandler().Handle(
            new ScheduleLockCommand(_admin.UserId, ReasonCategory.LeftCompany, Reason, Now.AddDays(1)),
            Token);

        Assert.Equal(UserAdminMessages.CannotLockSelf, result.Error);
        await _schedules.DidNotReceive().AddAsync(Arg.Any<LockSchedule>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ScheduleLock_AlreadyScheduled_Returns400()
    {
        _target.ScheduledLockId = Guid.NewGuid();
        _target.ScheduledLockAt = Now.AddDays(1);

        var result = await ScheduleHandler().Handle(
            new ScheduleLockCommand(_target.Id, ReasonCategory.LeftCompany, Reason, Now.AddDays(2)),
            Token);

        Assert.Equal(UserAdminMessages.LockAlreadyScheduled, result.Error);
        await _schedules.DidNotReceive().AddAsync(Arg.Any<LockSchedule>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ScheduleLock_Locked_Returns400()
    {
        _target.Status = UserStatus.Locked;

        var result = await ScheduleHandler().Handle(
            new ScheduleLockCommand(_target.Id, ReasonCategory.LeftCompany, Reason, Now.AddDays(1)),
            Token);

        Assert.Equal(UserAdminMessages.AlreadyLocked, result.Error);
    }

    [Fact]
    public async Task Schedule_UserWriteFails_IndexRowRemovedOrOrphanIgnored()
    {
        _users.ReplaceAsync(Arg.Any<User>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(StoreWriteResult.Conflict);
        var scheduleIdSeen = Guid.Empty;
        _schedules.AddAsync(Arg.Do<LockSchedule>(schedule => scheduleIdSeen = schedule.Id), Arg.Any<CancellationToken>())
            .Returns(StoreWriteResult.Written);

        var result = await ScheduleHandler().Handle(
            new ScheduleLockCommand(_target.Id, ReasonCategory.LeftCompany, Reason, Now.AddDays(1)),
            Token);

        Assert.False(result.IsSuccess);
        await _schedules.Received(1).DeleteAsync(
            Arg.Is<LockSchedule>(schedule => schedule.Id == scheduleIdSeen),
            Arg.Any<CancellationToken>());
        Assert.Empty(_auditLog.Entries);
    }

    [Fact]
    public async Task Cancel_ScheduleIdMismatch_Returns404AndKeepsSchedule()
    {
        var liveSchedule = Guid.NewGuid();
        _target.ScheduledLockId = liveSchedule;
        _target.ScheduledLockAt = Now.AddDays(1);

        var result = await CancelHandler().Handle(
            new CancelScheduledLockCommand(_target.Id, Guid.NewGuid(), ReasonCategory.LeftCompany, Reason),
            Token);

        Assert.Equal(ResultFailureKind.NotFound, result.FailureKind);
        await _users.DidNotReceive().ReplaceAsync(Arg.Any<User>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        Assert.Empty(_auditLog.Entries);
    }

    [Fact]
    public async Task Cancel_AfterLockAt_Returns400WithoutWriting()
    {
        var scheduleId = Guid.NewGuid();
        _target.ScheduledLockId = scheduleId;
        _target.ScheduledLockAt = Now.AddMinutes(-1);

        var result = await CancelHandler().Handle(
            new CancelScheduledLockCommand(_target.Id, scheduleId, ReasonCategory.LeftCompany, Reason),
            Token);

        Assert.Equal(UserAdminMessages.LockTimePassed, result.Error);
        await _users.DidNotReceive().ReplaceAsync(Arg.Any<User>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Cancel_ApplyWonRace_Returns400AlreadyLocked()
    {
        var scheduleId = Guid.NewGuid();
        _target.Status = UserStatus.Locked;
        _target.ScheduledLockId = scheduleId;
        _target.ScheduledLockAt = Now.AddDays(1);

        var result = await CancelHandler().Handle(
            new CancelScheduledLockCommand(_target.Id, scheduleId, ReasonCategory.LeftCompany, Reason),
            Token);

        Assert.Equal(UserAdminMessages.AlreadyLocked, result.Error);
        await _users.DidNotReceive().ReplaceAsync(Arg.Any<User>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CancelScheduledLock_OwnSchedule_Returns400AndScheduleStays()
    {
        var result = await CancelHandler().Handle(
            new CancelScheduledLockCommand(_admin.UserId, Guid.NewGuid(), ReasonCategory.LeftCompany, Reason),
            Token);

        Assert.Equal(UserAdminMessages.CannotCancelOwnScheduledLock, result.Error);
        await _users.DidNotReceive().ReplaceAsync(Arg.Any<User>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AdminActorGuard_DueSchedule_ReturnsNull()
    {
        var admin = NewUser(_admin.UserId, isAdmin: true);
        admin.ScheduledLockId = Guid.NewGuid();
        admin.ScheduledLockAt = Now;
        _users.GetAsync(_admin.UserId, Arg.Any<CancellationToken>()).Returns(_ => Stored(admin));

        var actor = await new AdminActorGuard(_admin, _users, _time).RequireAsync(Token);

        Assert.Null(actor);
    }

    private static User NewUser(Guid id, bool isAdmin) => new()
    {
        Id = id,
        DisplayName = "Test user",
        Status = UserStatus.Active,
        IsAdmin = isAdmin,
        CreatedAt = Now,
        LastSignInAt = Now,
    };

    private static User Copy(User user)
    {
        var copy = NewUser(user.Id, user.IsAdmin);
        copy.Status = user.Status;
        copy.ScheduledLockId = user.ScheduledLockId;
        copy.ScheduledLockAt = user.ScheduledLockAt;
        return copy;
    }

    private static Versioned<User>? Stored(User user) => new(user, "user-etag");

    private ScheduleLockCommandHandler ScheduleHandler() => new(
        new AdminActorGuard(_admin, _users, _time),
        Audit(),
        _schedules,
        _users,
        _cache,
        new StubRequestMetadata(),
        _time,
        NullLogger<ScheduleLockCommandHandler>.Instance);

    private CancelScheduledLockCommandHandler CancelHandler() => new(
        new AdminActorGuard(_admin, _users, _time),
        Audit(),
        _schedules,
        _users,
        _cache,
        new StubRequestMetadata(),
        _time,
        NullLogger<CancelScheduledLockCommandHandler>.Instance);

    private AdminAuditWriter Audit() => new(_auditLog, _time, NullLogger<AdminAuditWriter>.Instance);
}
