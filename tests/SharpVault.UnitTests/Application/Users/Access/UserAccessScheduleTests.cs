// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.Users.Access;
using SharpVault.Domain.Audit;
using SharpVault.Domain.Users;
using SharpVault.Infrastructure.Users;
using SharpVault.UnitTests.Support;

namespace SharpVault.UnitTests.Application.Users.Access;

[Trait("Category", "Security")]
public sealed class UserAccessScheduleTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2027, 1, 4, 8, 0, 0, TimeSpan.Zero);

    private readonly IUserStore _store = Substitute.For<IUserStore>();
    private readonly IAuditLog _audit = Substitute.For<IAuditLog>();
    private readonly FakeTimeProvider _time = new(Start);
    private readonly UserAccessOptions _options = new() { CacheTtl = TimeSpan.FromSeconds(30) };
    private readonly UserAccessCache _cache;
    private readonly LockedAccessAuditThrottle _throttle;
    private readonly UserAccessGate _gate;
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _scheduleId = Guid.NewGuid();

    public UserAccessScheduleTests()
    {
        _cache = new UserAccessCache(Options.Create(_options), _time);
        _throttle = new LockedAccessAuditThrottle(Options.Create(_options), _time);
        _gate = new UserAccessGate(
            _store,
            _audit,
            _cache,
            _throttle,
            _time,
            Options.Create(_options),
            new RecordingLogger<UserAccessGate>());
        _store.ReplaceAsync(Arg.Any<User>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(StoreWriteResult.Written);
    }

    public void Dispose()
    {
        _cache.Dispose();
        _throttle.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Gate_DueScheduleNotApplied_Denied()
    {
        StoredRowIs(Row(scheduledLockAt: Start.AddMinutes(-1), lastSignInAt: Start));

        var decision = await _gate.CheckAsync(SignedIn(), Token);

        Assert.Equal(UserAccessDecision.Denied, decision);
        await _store.DidNotReceive().ReplaceAsync(Arg.Any<User>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _audit.Received(1).AppendAsync(
            Arg.Is<AuditEntry>(entry => entry.EventType == AuditEventType.LockedUserDenied && entry.ActorId == _userId),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Gate_CachedActiveEntryPassesLockAt_DeniedWithoutStorageRead()
    {
        _cache.Set(_userId, new CachedUserAccess(UserStatus.Active, Start, false, null, Start.AddSeconds(-1)));

        var decision = await _gate.CheckAsync(SignedIn(), Token);

        Assert.Equal(UserAccessDecision.Denied, decision);
        await _store.DidNotReceive().GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Gate_SignInDue_PendingSchedule_KeepsSchedule()
    {
        StoredRowIs(Row(scheduledLockAt: Start.AddDays(1), lastSignInAt: Start.AddHours(-2)));
        User? written = null;
        _store.ReplaceAsync(Arg.Do<User>(user => written = user), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(StoreWriteResult.Written);

        var decision = await _gate.CheckAsync(SignedIn(), Token);

        Assert.Equal(UserAccessDecision.Allowed, decision);
        Assert.NotNull(written);
        Assert.Equal(_scheduleId, written.ScheduledLockId);
        Assert.Equal(Start.AddDays(1), written.ScheduledLockAt);
    }

    [Fact]
    public async Task Gate_RoleChanged_PendingSchedule_KeepsSchedule()
    {
        StoredRowIs(Row(scheduledLockAt: Start.AddDays(1), lastSignInAt: Start));
        User? written = null;
        _store.ReplaceAsync(Arg.Do<User>(user => written = user), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(StoreWriteResult.Written);

        var decision = await _gate.CheckAsync(SignedIn(isAdmin: true, tokenIssuedAt: Start), Token);

        Assert.Equal(UserAccessDecision.Allowed, decision);
        Assert.NotNull(written);
        Assert.True(written.IsAdmin);
        Assert.Equal(_scheduleId, written.ScheduledLockId);
        Assert.Equal(Start.AddDays(1), written.ScheduledLockAt);
    }

    [Fact]
    public async Task Gate_LockedUserManyRequests_OneDeniedAuditPerInterval()
    {
        StoredRowIs(Row(status: UserStatus.Locked, lastSignInAt: Start));

        for (var request = 0; request < 50; request++)
        {
            Assert.Equal(UserAccessDecision.Denied, await _gate.CheckAsync(SignedIn(), Token));
        }

        await _audit.Received(1).AppendAsync(
            Arg.Is<AuditEntry>(entry => entry.EventType == AuditEventType.LockedUserDenied),
            Arg.Any<CancellationToken>());
        await _store.Received(1).GetAsync(_userId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Gate_DeniedAuditFails_StillDenied()
    {
        StoredRowIs(Row(status: UserStatus.Locked, lastSignInAt: Start));
        _audit.AppendAsync(Arg.Any<AuditEntry>(), Arg.Any<CancellationToken>()).ThrowsAsync(new IOException("disk"));

        var decision = await _gate.CheckAsync(SignedIn(), Token);

        Assert.Equal(UserAccessDecision.Denied, decision);
    }

    [Theory]
    [InlineData(14, 59, false)]
    [InlineData(15, 0, true)]
    public void Throttle_ClaimsOncePerInterval(int minutes, int seconds, bool claimedAgain)
    {
        Assert.True(_throttle.TryClaim(_userId));

        _time.Advance(new TimeSpan(0, minutes, seconds));

        Assert.Equal(claimedAgain, _throttle.TryClaim(_userId));
    }

    private void StoredRowIs(User? user) =>
        _store.GetAsync(_userId, Arg.Any<CancellationToken>()).Returns(user is null ? null : new Versioned<User>(user, "etag-1"));

    private User Row(
        UserStatus status = UserStatus.Active,
        DateTimeOffset? scheduledLockAt = null,
        DateTimeOffset? lastSignInAt = null) => new()
    {
        Id = _userId,
        DisplayName = "Alice Example",
        Email = "alice@example.test",
        Status = status,
        CreatedAt = Start.AddDays(-30),
        LastSignInAt = lastSignInAt ?? Start,
        IsAdmin = false,
        ScheduledLockId = scheduledLockAt is null ? null : _scheduleId,
        ScheduledLockAt = scheduledLockAt,
    };

    private SignedInUser SignedIn(bool isAdmin = false, DateTimeOffset? tokenIssuedAt = null) =>
        new(_userId, "Alice Example", "alice@example.test", "203.0.113.7", isAdmin, tokenIssuedAt);
}
