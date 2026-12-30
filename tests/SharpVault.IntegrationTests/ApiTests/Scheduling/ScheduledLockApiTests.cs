// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Domain.Audit;
using SharpVault.Dtos;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Storage;
using SharpVault.IntegrationTests.Support;
using SharpVault.IntegrationTests.Vault;

namespace SharpVault.IntegrationTests.ApiTests.Scheduling;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class ScheduledLockApiTests(ApiTestFactory factory) : ScheduledLockTestBase(factory)
{
    private const string OtherReason = "Withdrawn by the second administrator";

    [Fact]
    public async Task ScheduleLock_Success_StoresRowIndexAndAudit()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        var lockAt = clock.GetUtcNow().AddDays(1);

        var summary = await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, lockAt);

        Assert.Equal(lockAt, summary.ScheduledLockAt);
        var row = await RequireUserRowAsync(TestUsers.User.ObjectId);
        Assert.Equal(summary.ScheduledLockId, row.GetGuid(UserColumns.ScheduledLockId));
        Assert.Equal(lockAt, row.GetDateTimeOffset(UserColumns.ScheduledLockAt));
        var index = Assert.Single(await ListScheduleRowsAsync());
        Assert.Equal(summary.ScheduledLockId, index.GetGuid("ScheduleId"));
        Assert.Equal(TestUsers.User.ObjectId, index.GetGuid("UserId"));
        Assert.Equal(1, await CountAuditAsync(AuditEventType.UserLockScheduled, TestUsers.User.ObjectId));
    }

    [Fact]
    public async Task ScheduleLock_AlreadyScheduled_Returns400AndKeepsFirstSchedule()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.SecondAdmin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddDays(1));
        var first = await ScheduledIdOfAsync(TestUsers.User.ObjectId);

        var second = await ScheduleAsync(TestUsers.SecondAdmin, TestUsers.User, clock.GetUtcNow().AddDays(2));

        await ExpectStatusAsync(second, HttpStatusCode.BadRequest);
        Assert.Equal(first, await ScheduledIdOfAsync(TestUsers.User.ObjectId));
        Assert.Single(await ListScheduleRowsAsync());
    }

    [Fact]
    public async Task ScheduleLock_Locked_Returns400AndWritesNoIndexRow()
    {
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await LockRawAsync(TestUsers.Admin, TestUsers.User.ObjectId);

        var response = await ScheduleAsync(TestUsers.Admin, TestUsers.User, DateTimeOffset.UtcNow.AddDays(1));

        await ExpectStatusAsync(response, HttpStatusCode.BadRequest);
        Assert.Empty(await ListScheduleRowsAsync());
    }

    [Fact]
    public async Task ScheduleLock_Self_Returns400AndWritesNothing()
    {
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.SecondAdmin);

        var response = await ScheduleAsync(TestUsers.Admin, TestUsers.Admin, DateTimeOffset.UtcNow.AddDays(1));

        await ExpectStatusAsync(response, HttpStatusCode.BadRequest);
        Assert.Empty(await ListScheduleRowsAsync());
        Assert.Equal(0, await CountAuditAsync(AuditEventType.UserLockScheduled, TestUsers.Admin.ObjectId));
    }

    [Fact]
    public async Task ScheduleLock_SecondsGiven_FlooredToMinute()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);

        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddDays(1).AddSeconds(45));

        var row = await RequireUserRowAsync(TestUsers.User.ObjectId);
        Assert.Equal(clock.GetUtcNow().AddDays(1), row.GetDateTimeOffset(UserColumns.ScheduledLockAt));
    }

    [Fact]
    public async Task ScheduleLock_UnknownBodyField_Returns400AndWritesNothing()
    {
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        var json = ScheduleJson(DateTimeOffset.UtcNow.AddDays(1)).Replace("}", ",\"lockedBy\":\"someone\"}", StringComparison.Ordinal);

        var response = await ScheduleRawAsync(TestUsers.Admin, TestUsers.User.ObjectId, json);

        await ExpectStatusAsync(response, HttpStatusCode.BadRequest);
        Assert.Empty(await ListScheduleRowsAsync());
    }

    [Fact]
    public async Task ScheduleLock_AuditActorIsCaller()
    {
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, DateTimeOffset.UtcNow.AddDays(1));

        var row = Assert.Single(await ListAllAuditRowsAsync(), audit =>
            audit.GetString("EventType") == AuditEventType.UserLockScheduled.ToString());
        Assert.Equal(TestUsers.Admin.ObjectId.ToString(), row.GetString("ActorId"));
    }

    [Fact]
    public async Task ScheduleLock_OverRateLimit_Returns429()
    {
        var limited = Factory.WithWebHostBuilder(builder =>
            builder.UseSetting("VaultRateLimits:AdminActionsPerMinute", "2"));
        UseHost(limited);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        var lockAt = DateTimeOffset.UtcNow.AddDays(1);

        await ExpectStatusAsync(await ScheduleAsync(TestUsers.Admin, TestUsers.User, lockAt), HttpStatusCode.OK);
        await ExpectStatusAsync(await CancelRawAsync(TestUsers.Admin, TestUsers.User.ObjectId, await ScheduledIdOfAsync(TestUsers.User.ObjectId)), HttpStatusCode.OK);
        var third = await ScheduleAsync(TestUsers.Admin, TestUsers.User, lockAt);

        await ExpectStatusAsync(third, HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task ScheduleLock_ConcurrentSignInWrite_RetriesAndKeepsBoth()
    {
        var clock = new FakeTimeProvider(ClockStart);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        var signedInAt = clock.GetUtcNow().AddHours(3);
        var interleaved = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
            services.Replace(ServiceDescriptor.Singleton<IUserStore>(sp => new InterleavingUserStore(
                ActivatorUtilities.CreateInstance<SharpVault.Infrastructure.Users.TableUserStore>(sp),
                TestUsers.User.ObjectId,
                _ => BumpLastSignInAsync(TestUsers.User.ObjectId, signedInAt))));
        }));
        UseHost(interleaved);
        var lockAt = clock.GetUtcNow().AddDays(1);

        var summary = await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, lockAt);

        var row = await RequireUserRowAsync(TestUsers.User.ObjectId);
        Assert.Equal(summary.ScheduledLockId, row.GetGuid(UserColumns.ScheduledLockId));
        Assert.Equal(signedInAt, row.GetDateTimeOffset(UserColumns.LastSignInAt));
    }

    [Fact]
    public async Task CancelScheduledLock_Success_ClearsRowDeletesIndexAndAudits()
    {
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, DateTimeOffset.UtcNow.AddDays(1));
        var scheduleId = await ScheduledIdOfAsync(TestUsers.User.ObjectId);

        var response = await CancelRawAsync(TestUsers.Admin, TestUsers.User.ObjectId, scheduleId);

        await ExpectStatusAsync(response, HttpStatusCode.OK);
        var row = await RequireUserRowAsync(TestUsers.User.ObjectId);
        Assert.Null(row.GetGuid(UserColumns.ScheduledLockId));
        Assert.Null(row.GetDateTimeOffset(UserColumns.ScheduledLockAt));
        Assert.Empty(await ListScheduleRowsAsync());
        Assert.Equal(1, await CountAuditAsync(AuditEventType.UserLockScheduleCancelled, TestUsers.User.ObjectId));
    }

    [Fact]
    public async Task CancelScheduledLock_OwnSchedule_Returns400AndScheduleStays()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.SecondAdmin);
        var scheduleId = Guid.NewGuid();
        await SetScheduleRawAsync(TestUsers.Admin.ObjectId, scheduleId, clock.GetUtcNow().AddDays(1));
        await InsertScheduleIndexRowAsync(TestUsers.Admin.ObjectId, scheduleId, clock.GetUtcNow().AddDays(1));

        var response = await CancelRawAsync(TestUsers.Admin, TestUsers.Admin.ObjectId, scheduleId);

        await ExpectStatusAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal(scheduleId, await ScheduledIdOfAsync(TestUsers.Admin.ObjectId));
        Assert.Single(await ListScheduleRowsAsync());
    }

    [Fact]
    public async Task Cancel_AfterLockAt_Returns400AndKeepsSchedule()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddMinutes(5));
        var scheduleId = await ScheduledIdOfAsync(TestUsers.User.ObjectId);
        clock.Advance(TimeSpan.FromMinutes(5));

        var response = await CancelRawAsync(TestUsers.Admin, TestUsers.User.ObjectId, scheduleId);

        await ExpectStatusAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal(scheduleId, await ScheduledIdOfAsync(TestUsers.User.ObjectId));
    }

    [Fact]
    public async Task Cancel_ApplyWonRace_Returns400AlreadyLocked()
    {
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, DateTimeOffset.UtcNow.AddDays(1));
        var scheduleId = await ScheduledIdOfAsync(TestUsers.User.ObjectId);
        await SetStatusRawAsync(TestUsers.User.ObjectId, UserRows.LockedStatus);

        var response = await CancelRawAsync(TestUsers.Admin, TestUsers.User.ObjectId, scheduleId);

        await ExpectStatusAsync(response, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Cancel_ScheduleIdMismatch_Returns404AndKeepsSchedule()
    {
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, DateTimeOffset.UtcNow.AddDays(1));
        var liveSchedule = await ScheduledIdOfAsync(TestUsers.User.ObjectId);

        var response = await CancelRawAsync(TestUsers.Admin, TestUsers.User.ObjectId, Guid.NewGuid(), CategoryReasonJson(OtherReason));

        await ExpectStatusAsync(response, HttpStatusCode.NotFound);
        Assert.Equal(liveSchedule, await ScheduledIdOfAsync(TestUsers.User.ObjectId));
        Assert.Single(await ListScheduleRowsAsync());
    }

    [Fact]
    public async Task ListUsers_ReturnsScheduledLockFields()
    {
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        var summary = await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, DateTimeOffset.UtcNow.AddDays(1));

        using var response = await ApiAs(TestUsers.Admin).SendRawAsync(HttpMethod.Get, AdminUsersPath, null, null);

        await ExpectStatusAsync(response, HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync(Token);
        Assert.Contains(summary.ScheduledLockId!.Value.ToString("D"), body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("scheduledLockAt", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Me_PendingSchedule_NotInResponse()
    {
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, DateTimeOffset.UtcNow.AddDays(1));
        var scheduleId = await ScheduledIdOfAsync(TestUsers.User.ObjectId);

        using var response = await ApiAs(TestUsers.User).SendRawAsync(HttpMethod.Get, MePath, null, null);

        await ExpectStatusAsync(response, HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync(Token);
        AssertNoReasonText(body, LockReason);
        Assert.DoesNotContain(scheduleId.ToString("D"), body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("schedul", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Me_DueScheduleJobDisabled_Returns403()
    {
        await InsertDueUserAsync(TestUsers.User.ObjectId, Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(-1));

        using var response = await ApiAs(TestUsers.User).SendRawAsync(HttpMethod.Get, MePath, null, null);

        await ExpectStatusAsync(response, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task SessionCheck_DueSchedule_Returns403()
    {
        await InsertDueUserAsync(TestUsers.User.ObjectId, Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(-1));

        using var response = await ApiAs(TestUsers.User).SendRawAsync(HttpMethod.Post, ApiRoutes.MeSessionCheck, null, null);

        await ExpectStatusAsync(response, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task LockedUser_FirstRequestWritesOneDeniedRow_SecondWritesNone()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await LockRawAsync(TestUsers.Admin, TestUsers.User.ObjectId);

        await ExpectStatusAsync(await ApiAs(TestUsers.User).SendRawAsync(HttpMethod.Get, MePath, null, null), HttpStatusCode.Forbidden);
        Assert.Equal(1, await DeniedRowsForAsync(TestUsers.User.ObjectId));
        await ExpectStatusAsync(await ApiAs(TestUsers.User).SendRawAsync(HttpMethod.Get, MePath, null, null), HttpStatusCode.Forbidden);

        Assert.Equal(1, await DeniedRowsForAsync(TestUsers.User.ObjectId));
    }

    private async Task<int> DeniedRowsForAsync(Guid userId) =>
        (await ListAllAuditRowsAsync()).Count(row => row.GetString("EventType") == AuditEventType.LockedUserDenied.ToString()
            && row.GetString("ActorId") == userId.ToString());

    private async Task BumpLastSignInAsync(Guid oid, DateTimeOffset signedInAt)
    {
        var row = await RequireUserRowAsync(oid);
        row[UserColumns.LastSignInAt] = signedInAt;
        await GetUsersTable().UpdateEntityAsync(row, row.ETag, Azure.Data.Tables.TableUpdateMode.Replace, Token);
    }

}
