// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.Users.Commands;
using SharpVault.Application.Features.Users.Common;
using SharpVault.Application.Features.Vault.Common;
using SharpVault.Domain.Audit;
using SharpVault.Domain.Users;
using SharpVault.UnitTests.Support;
using SharpVault.UnitTests.Support.Vault;

namespace SharpVault.UnitTests.Application.Users;

[Trait("Category", "Security")]
[Collection(MapsterGlobalSettings.Name)]
public sealed class ScheduledLockWriteFailureTests
{
    private const string Reason = "Last working day at the company";
    private static readonly DateTimeOffset Now = new(2027, 1, 4, 8, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan WaitBound = TimeSpan.FromSeconds(10);
    private static readonly DateTimeOffset LockAt = Now.AddDays(1);

    private readonly IUserStore _users = Substitute.For<IUserStore>();
    private readonly IUserAccessCache _cache = Substitute.For<IUserAccessCache>();
    private readonly ILockScheduleStore _schedules = Substitute.For<ILockScheduleStore>();
    private readonly RecordingAuditLog _auditLog = new();
    private readonly FakeTimeProvider _time = new(Now);
    private readonly StubRequestMetadata _metadata = new();
    private readonly StubCurrentUser _admin = new(Guid.NewGuid(), isAdmin: true);
    private readonly User _target = NewUser(Guid.NewGuid(), isAdmin: false);

    public ScheduledLockWriteFailureTests()
    {
        GlobalMapping.EnsureApplicationMappings();
        _users.GetAsync(_admin.UserId, Arg.Any<CancellationToken>())
            .Returns(_ => Stored(NewUser(_admin.UserId, isAdmin: true)));
        _users.GetAsync(_target.Id, Arg.Any<CancellationToken>()).Returns(_ => Stored(Copy(_target)));
        _schedules.AddAsync(Arg.Any<LockSchedule>(), Arg.Any<CancellationToken>()).Returns(StoreWriteResult.Written);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Schedule_UserWriteThrowsAfterCommit_KeepsIndexRow()
    {
        _users.ReplaceAsync(Arg.Any<User>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<StoreWriteResult>(call =>
            {
                Commit(call.Arg<User>());
                throw new TimeoutException();
            });

        await Assert.ThrowsAsync<TimeoutException>(() => ScheduleHandler().Handle(ScheduleCommand(), Token));

        Assert.NotNull(_target.ScheduledLockAt);
        await _schedules.DidNotReceive().DeleteAsync(Arg.Any<LockSchedule>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Schedule_RetriedWriteReportsConflictAfterCommit_SucceedsAuditsAndKeepsIndexRow()
    {
        _users.ReplaceAsync(Arg.Any<User>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                Commit(call.Arg<User>());
                return StoreWriteResult.Conflict;
            });

        var result = await ScheduleHandler().Handle(ScheduleCommand(), Token);

        Assert.True(result.IsSuccess);
        Assert.Single(_auditLog.Entries, entry => entry.EventType == AuditEventType.UserLockScheduled);
        await _schedules.DidNotReceive().DeleteAsync(Arg.Any<LockSchedule>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Schedule_OtherAdminScheduledFirst_IsRejectedAndRemovesOwnIndexRow()
    {
        var otherSchedule = Guid.NewGuid();
        _users.ReplaceAsync(Arg.Any<User>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                _target.ScheduledLockId = otherSchedule;
                _target.ScheduledLockAt = LockAt;
                return StoreWriteResult.Conflict;
            });

        var result = await ScheduleHandler().Handle(ScheduleCommand(), Token);

        Assert.Equal(UserAdminMessages.LockAlreadyScheduled, result.Error);
        Assert.Empty(_auditLog.Entries);
        await _schedules.Received(1).DeleteAsync(Arg.Is<LockSchedule>(schedule => schedule.Id != otherSchedule), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Cancel_IndexDeleteFails_IsStillAuditedAndSucceeds()
    {
        var scheduleId = Guid.NewGuid();
        _target.ScheduledLockId = scheduleId;
        _target.ScheduledLockAt = LockAt;
        _users.ReplaceAsync(Arg.Any<User>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                Commit(call.Arg<User>());
                return StoreWriteResult.Written;
            });
        _schedules.DeleteAsync(Arg.Any<LockSchedule>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new TimeoutException()));

        var exception = await Record.ExceptionAsync(() => CancelHandler().Handle(
            new CancelScheduledLockCommand(_target.Id, scheduleId, ReasonCategory.LeftCompany, Reason), Token));

        Assert.Null(_target.ScheduledLockAt);
        Assert.Single(_auditLog.Entries, entry => entry.EventType == AuditEventType.UserLockScheduleCancelled);
        Assert.Null(exception);
    }

    [Fact]
    public async Task Cancel_OtherAdminCancelledFirst_IsNotFoundAndNotAudited()
    {
        var scheduleId = Guid.NewGuid();
        _target.ScheduledLockId = scheduleId;
        _target.ScheduledLockAt = LockAt;
        OtherAdminMakesTheSameChangeFirst();

        var result = await CancelHandler().Handle(
            new CancelScheduledLockCommand(_target.Id, scheduleId, ReasonCategory.LeftCompany, Reason), Token);

        Assert.Equal(ResultFailureKind.NotFound, result.FailureKind);
        Assert.Empty(_auditLog.Entries);
    }

    [Fact]
    public async Task Cancel_NewerScheduleAfterConflict_IsNotFoundAndNotAudited()
    {
        var scheduleId = Guid.NewGuid();
        _target.ScheduledLockId = scheduleId;
        _target.ScheduledLockAt = LockAt;
        _users.ReplaceAsync(Arg.Any<User>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                _target.ScheduledLockId = Guid.NewGuid();
                return StoreWriteResult.Conflict;
            });

        var result = await CancelHandler().Handle(
            new CancelScheduledLockCommand(_target.Id, scheduleId, ReasonCategory.LeftCompany, Reason), Token);

        Assert.Equal(ResultFailureKind.NotFound, result.FailureKind);
        Assert.Empty(_auditLog.Entries);
    }

    [Theory]
    [InlineData(UserStatus.Active, UserStatus.Locked, UserAdminMessages.AlreadyLocked)]
    [InlineData(UserStatus.Locked, UserStatus.Active, UserAdminMessages.AlreadyActive)]
    public async Task SetStatus_OtherAdminMadeTheSameChangeFirst_IsRejectedAndClearsCache(UserStatus from, UserStatus to, string alreadyMessage)
    {
        _target.Status = from;
        OtherAdminMakesTheSameChangeFirst();

        var result = await new UserStatusWriter(_users, _cache, _time).SetStatusAsync(_target.Id, to, alreadyMessage, Token);

        Assert.Equal(alreadyMessage, result.Error);
        Assert.Equal(to, _target.Status);
        _cache.Received().Invalidate(_target.Id);
    }

    [Theory]
    [InlineData(UserStatus.Active, UserStatus.Locked)]
    [InlineData(UserStatus.Locked, UserStatus.Active)]
    public async Task SetStatus_RequestDroppedWhileTheWriteIsInFlight_StillReportsSuccess(UserStatus from, UserStatus to)
    {
        _target.Status = from;
        using var request = new CancellationTokenSource();
        ReplaceCommitsThenTheRequestDrops(request);

        var result = await new UserStatusWriter(_users, _cache, _time).SetStatusAsync(_target.Id, to, string.Empty, request.Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(to, _target.Status);
        _cache.Received().Invalidate(_target.Id);
    }

    [Fact]
    public async Task Schedule_RequestDroppedWhileTheWriteIsInFlight_IsStillAudited()
    {
        using var request = new CancellationTokenSource();
        ReplaceCommitsThenTheRequestDrops(request);

        var result = await ScheduleHandler().Handle(ScheduleCommand(), request.Token);

        Assert.True(result.IsSuccess);
        Assert.Single(_auditLog.Entries, entry => entry.EventType == AuditEventType.UserLockScheduled);
    }

    [Fact]
    public async Task Cancel_RequestDroppedWhileTheWriteIsInFlight_IsStillAudited()
    {
        var scheduleId = GivenASchedule();
        using var request = new CancellationTokenSource();
        ReplaceCommitsThenTheRequestDrops(request);

        var result = await CancelHandler().Handle(
            new CancelScheduledLockCommand(_target.Id, scheduleId, ReasonCategory.LeftCompany, Reason), request.Token);

        Assert.True(result.IsSuccess);
        Assert.Single(_auditLog.Entries, entry => entry.EventType == AuditEventType.UserLockScheduleCancelled);
    }

    [Fact]
    public async Task SetStatus_StoreHangs_StopsAtTheTimeLimit()
    {
        _users.GetAsync(_target.Id, Arg.Any<CancellationToken>())
            .Returns(call => HangUntilCancelled<Versioned<User>?>(call.Arg<CancellationToken>()));
        var writing = new UserStatusWriter(_users, _cache, _time).SetStatusAsync(_target.Id, UserStatus.Locked, UserAdminMessages.AlreadyLocked, Token);

        _time.Advance(VaultLimits.CommittedAuditTimeout);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => writing.WaitAsync(WaitBound, Token));
    }

    private static async Task<T> HangUntilCancelled<T>(CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        throw new InvalidOperationException("An endless delay ended without cancellation.");
    }

    private Guid GivenASchedule()
    {
        var scheduleId = Guid.NewGuid();
        _target.ScheduledLockId = scheduleId;
        _target.ScheduledLockAt = LockAt;
        return scheduleId;
    }

    private void ReplaceCommitsThenTheRequestDrops(CancellationTokenSource request) =>
        _users.ReplaceAsync(Arg.Any<User>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                Commit(call.Arg<User>());
                request.Cancel();
                call.Arg<CancellationToken>().ThrowIfCancellationRequested();
                return StoreWriteResult.Written;
            });

    private void OtherAdminMakesTheSameChangeFirst() =>
        _users.ReplaceAsync(Arg.Any<User>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                Commit(call.Arg<User>());
                return StoreWriteResult.Conflict;
            });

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

    private void Commit(User written)
    {
        _target.Status = written.Status;
        _target.ScheduledLockId = written.ScheduledLockId;
        _target.ScheduledLockAt = written.ScheduledLockAt;
    }

    private ScheduleLockCommand ScheduleCommand() => new(_target.Id, ReasonCategory.LeftCompany, Reason, LockAt);

    private AdminAuditWriter Audit() => new(_auditLog, _time, NullLogger<AdminAuditWriter>.Instance);

    private ScheduleLockCommandHandler ScheduleHandler() => new(
        new AdminActorGuard(_admin, _users, _time),
        Audit(),
        _schedules,
        _users,
        _cache,
        _metadata,
        _time,
        NullLogger<ScheduleLockCommandHandler>.Instance);

    private CancelScheduledLockCommandHandler CancelHandler() => new(
        new AdminActorGuard(_admin, _users, _time),
        Audit(),
        _schedules,
        _users,
        _cache,
        _metadata,
        _time,
        NullLogger<CancelScheduledLockCommandHandler>.Instance);
}
