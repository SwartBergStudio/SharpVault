// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Features.Users.Scheduling;
using SharpVault.Domain.Audit;
using SharpVault.Domain.Users;
using SharpVault.Infrastructure.Maintenance;
using SharpVault.Infrastructure.Storage;
using SharpVault.Infrastructure.Users;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Storage;
using SharpVault.IntegrationTests.Support;

namespace SharpVault.IntegrationTests.ApiTests.Scheduling;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class ScheduledLockRunnerTests(ApiTestFactory factory) : ScheduledLockTestBase(factory)
{
    private const string AuditFailed = nameof(AuditEventType.ScheduledLockFailed);
    private const int DueCount = 101;

    [Fact]
    public async Task Runner_DueLock_LocksAuditsDeletesIndexAndCountsApplied()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(6));

        var result = await RunDueLocksAsync();

        Assert.True(result.Applied == 1, $"Run result: {result}");
        Assert.Equal(UserRows.LockedStatus, await ReadStatusAsync(TestUsers.User.ObjectId));
        Assert.Null((await RequireUserRowAsync(TestUsers.User.ObjectId)).GetDateTimeOffset(UserColumns.ScheduledLockAt));
        Assert.Empty(await ListScheduleRowsAsync());
        Assert.Equal(1, await CountAuditAsync(AuditEventType.ScheduledLockApplied, TestUsers.User.ObjectId));
    }

    [Fact]
    public async Task Runner_AppliedAuditWrittenBeforeTheLockWrite()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(6));
        StorageRequests.Clear();

        await RunDueLocksAsync();

        var requests = StorageRequests.Requests;
        var audit = requests.ToList().FindIndex(request => request.Method == "POST" && request.Path.Contains("/AuditLog", StringComparison.Ordinal));
        var userWrite = requests.ToList().FindIndex(request => request.Method != "GET" && request.Path.Contains("/Users", StringComparison.Ordinal));
        Assert.True(audit >= 0, "The applied audit row was not written.");
        Assert.True(userWrite > audit, "The lock was written before its audit row.");
    }

    [Fact]
    public async Task Runner_SavedWriteReportedAsConflict_FinishesAsApplied()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(6));
        UseHost(ConflictingUserHost(clock, TestUsers.User.ObjectId, UserStatus.Locked, commitFirst: true));

        var result = await RunDueLocksAsync();

        Assert.True(result.Applied == 1, $"Run result: {result}");
        Assert.Equal(UserRows.LockedStatus, await ReadStatusAsync(TestUsers.User.ObjectId));
        Assert.Equal(1, await CountAuditAsync(AuditEventType.ScheduledLockApplied, TestUsers.User.ObjectId));
        Assert.Empty(await ListScheduleRowsAsync());
    }

    [Fact]
    public async Task Runner_TwoRunnersConcurrently_OneLockWrite()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(6));
        await using var second = CreateTimedFactory(clock, TimeSpan.Zero);

        var results = await Task.WhenAll(RunDueLocksAsync(), RunnerOn(second).RunOnceAsync(Token));

        Assert.Equal(1, results.Sum(result => result.Applied));
        Assert.Equal(1, await CountAuditAsync(AuditEventType.ScheduledLockApplied, TestUsers.User.ObjectId));
        Assert.Equal(UserRows.LockedStatus, await ReadStatusAsync(TestUsers.User.ObjectId));
    }

    [Fact]
    public async Task Runner_LeaseHeldByOther_SkipsWithoutWrites()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(6));
        await Host.Services.GetRequiredService<IMaintenanceLeaseStore>()
            .TryAcquireAsync(ScheduledLockRunner.LeaseName, "another-instance", TimeSpan.FromMinutes(2), Token);
        StorageRequests.Clear();

        var result = await RunDueLocksAsync();

        Assert.True(result.Skipped);
        Assert.Equal(0, result.Applied);
        Assert.Empty(WritesTo(TableNames.Users));
        Assert.Equal(UserRows.ActiveStatus, await ReadStatusAsync(TestUsers.User.ObjectId));
    }

    [Fact]
    public async Task Runner_NothingDue_NoLeaseCallAndNoWrites()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddDays(1));
        StorageRequests.Clear();

        var result = await RunDueLocksAsync();

        Assert.Equal(ScheduledLockRunResult.Idle, result);
        Assert.Empty(WritesTo(TableNames.Maintenance));
        Assert.Empty(WritesTo(TableNames.Users));
        Assert.Empty(WritesTo(TableNames.AuditLog));
    }

    [Fact]
    public async Task Runner_LeaseLost_StopsFurtherWrites()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseHost(CreateLeaseHost(clock));
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User, TestUsers.OtherUser);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddMinutes(5));
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.OtherUser, clock.GetUtcNow().AddMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(6));

        var result = await RunDueLocksAsync();

        Assert.True(result.LeaseLost);
        Assert.True(result.Applied == 1, $"Run result: {result}");
        var statuses = new[] { await ReadStatusAsync(TestUsers.User.ObjectId), await ReadStatusAsync(TestUsers.OtherUser.ObjectId) };
        Assert.Equal(1, statuses.Count(status => status == UserRows.LockedStatus));
    }

    [Fact]
    public async Task Runner_AuditFails_NoLockWrittenRetriedNextRun()
    {
        var clock = new FakeTimeProvider(ClockStart);
        var failed = 0;
        UseHost(RaceHost(clock, null, entry =>
        {
            if (entry.EventType == AuditEventType.ScheduledLockApplied && Interlocked.Exchange(ref failed, 1) == 0)
            {
                throw new IOException("The audit table is unavailable.");
            }

            return Task.CompletedTask;
        }));
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(6));

        var first = await RunDueLocksAsync();

        Assert.Equal(1, first.Failed);
        Assert.Equal(0, first.Applied);
        Assert.Equal(UserRows.ActiveStatus, await ReadStatusAsync(TestUsers.User.ObjectId));
        Assert.Single(await ListScheduleRowsAsync());

        var second = await RunDueLocksAsync();

        Assert.Equal(1, second.Applied);
        Assert.Equal(UserRows.LockedStatus, await ReadStatusAsync(TestUsers.User.ObjectId));
        Assert.Equal(1, await CountAuditAsync(AuditEventType.ScheduledLockApplied, TestUsers.User.ObjectId));
    }

    [Fact]
    public async Task Runner_MarkerSetIndexLeft_FinishesConsequencesWithoutSecondAudit()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddMinutes(5));
        var scheduleId = await ScheduledIdOfAsync(TestUsers.User.ObjectId);
        await SetStatusRawAsync(TestUsers.User.ObjectId, UserRows.LockedStatus);
        await SetScheduleRawAsync(TestUsers.User.ObjectId, scheduleId, null);
        clock.Advance(TimeSpan.FromMinutes(6));

        var result = await RunDueLocksAsync();

        Assert.True(result.Applied == 1, $"Run result: {result}");
        Assert.Equal(0, await CountAuditAsync(AuditEventType.ScheduledLockApplied, TestUsers.User.ObjectId));
        Assert.Empty(await ListScheduleRowsAsync());
    }

    [Fact]
    public async Task Runner_CancelWonRace_DeletesOrphanWithoutLocking()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddMinutes(5));
        await SetScheduleRawAsync(TestUsers.User.ObjectId, null, null);
        clock.Advance(TimeSpan.FromMinutes(6));

        var result = await RunDueLocksAsync();

        Assert.Equal(1, result.Removed);
        Assert.Equal(UserRows.ActiveStatus, await ReadStatusAsync(TestUsers.User.ObjectId));
        Assert.Empty(await ListScheduleRowsAsync());
        Assert.Equal(0, await CountAuditAsync(AuditEventType.ScheduledLockApplied, TestUsers.User.ObjectId));
    }

    [Fact]
    public async Task Runner_LastActiveAdmin_NotLockedAuditsFailedClearsSchedule()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.SecondAdmin);
        await ScheduleOkAsync(TestUsers.SecondAdmin, TestUsers.Admin, clock.GetUtcNow().AddMinutes(5));
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.SecondAdmin, clock.GetUtcNow().AddMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(6));

        await RunDueLocksAsync();

        var failedRows = (await ListAllAuditRowsAsync()).Where(row => row.GetString("EventType") == AuditFailed).ToList();
        Assert.Single(failedRows);
        var refused = Guid.Parse(failedRows[0].GetString("TargetId"));
        Assert.Equal(UserRows.ActiveStatus, await ReadStatusAsync(refused));
        Assert.Null((await RequireUserRowAsync(refused)).GetGuid(UserColumns.ScheduledLockId));
    }

    [Fact]
    public async Task Runner_TwoAdminsScheduledForSameTime_ExactlyOneLockedOtherStaysActive()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.SecondAdmin);
        await ScheduleOkAsync(TestUsers.SecondAdmin, TestUsers.Admin, clock.GetUtcNow().AddMinutes(5));
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.SecondAdmin, clock.GetUtcNow().AddMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(6));

        await RunDueLocksAsync();

        var statuses = new[] { await ReadStatusAsync(TestUsers.Admin.ObjectId), await ReadStatusAsync(TestUsers.SecondAdmin.ObjectId) };
        Assert.Equal(1, statuses.Count(status => status == UserRows.LockedStatus));
        Assert.Equal(1, statuses.Count(status => status == UserRows.ActiveStatus));
        var active = statuses[0] == UserRows.ActiveStatus ? TestUsers.Admin : TestUsers.SecondAdmin;
        Assert.Null((await RequireUserRowAsync(active.ObjectId)).GetGuid(UserColumns.ScheduledLockId));
    }

    [Fact]
    public async Task Runner_LastActiveAdminRefused_InvalidatesCacheSoAdminIsActiveAgain()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseHost(CreateTimedFactory(clock, ClockedTtl));
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.SecondAdmin);
        await ScheduleOkAsync(TestUsers.SecondAdmin, TestUsers.Admin, clock.GetUtcNow().AddMinutes(5));
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.SecondAdmin, clock.GetUtcNow().AddMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(6));
        await ExpectStatusAsync(await ApiAs(TestUsers.Admin).SendRawAsync(HttpMethod.Get, MePath, null, null), HttpStatusCode.Forbidden);
        await ExpectStatusAsync(await ApiAs(TestUsers.SecondAdmin).SendRawAsync(HttpMethod.Get, MePath, null, null), HttpStatusCode.Forbidden);

        await RunDueLocksAsync();

        var refusedRow = Assert.Single(await ListAllAuditRowsAsync(), row => row.GetString("EventType") == AuditFailed);
        var refused = refusedRow.GetString("TargetId") == TestUsers.Admin.ObjectId.ToString() ? TestUsers.Admin : TestUsers.SecondAdmin;
        await ExpectStatusAsync(await ApiAs(refused).SendRawAsync(HttpMethod.Get, MePath, null, null), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Runner_MoreThanHundredDue_RestNextRun()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseHost(CreateTimedFactory(clock, TimeSpan.Zero));
        var lockAt = clock.GetUtcNow().AddMinutes(5);
        var users = Enumerable.Range(0, DueCount).Select(_ => Guid.NewGuid()).ToList();
        foreach (var userId in users)
        {
            await InsertDueUserAsync(userId, Guid.NewGuid(), lockAt);
        }

        clock.Advance(TimeSpan.FromMinutes(6));
        var first = await RunDueLocksAsync();
        var second = await RunDueLocksAsync();

        Assert.Equal(LockScheduleLimits.MaxDuePerRun, first.Applied);
        Assert.Equal(DueCount - LockScheduleLimits.MaxDuePerRun, second.Applied);
        var locked = 0;
        foreach (var userId in users)
        {
            locked += await ReadStatusAsync(userId) == UserRows.LockedStatus ? 1 : 0;
        }

        Assert.Equal(DueCount, locked);
        Assert.Empty(await ListScheduleRowsAsync());
    }

    [Fact]
    public async Task Runner_DueQuery_UsesPartitionAndRowKeyRange()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddDays(1));
        StorageRequests.Clear();

        await RunDueLocksAsync();

        AssertNoQueryWithoutPartitionKey();
        var query = Assert.Single(RequestsTo(TableNames.LockSchedules), request => request.IsEntityQuery);
        Assert.Contains("RowKey lt", query.Filter, StringComparison.Ordinal);
        Assert.Contains("'due'", query.Filter, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ManualLock_PendingSchedule_ClearsScheduleRunnerOnlyDeletesIndex()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddMinutes(5));
        await ExpectStatusAsync(await LockRawAsync(TestUsers.Admin, TestUsers.User.ObjectId), HttpStatusCode.OK);
        var row = await RequireUserRowAsync(TestUsers.User.ObjectId);
        Assert.Null(row.GetGuid(UserColumns.ScheduledLockId));
        clock.Advance(TimeSpan.FromMinutes(6));

        var result = await RunDueLocksAsync();

        Assert.Equal(1, result.Removed);
        Assert.Equal(0, result.Applied);
        Assert.Equal(UserRows.LockedStatus, await ReadStatusAsync(TestUsers.User.ObjectId));
        Assert.Empty(await ListScheduleRowsAsync());
        Assert.Equal(0, await CountAuditAsync(AuditEventType.ScheduledLockApplied, TestUsers.User.ObjectId));
    }

    [Fact]
    public async Task Unlock_AfterScheduledApply_RunnerDoesNotRelock()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(6));
        await RunDueLocksAsync();
        await ExpectStatusAsync(await UnlockRawAsync(TestUsers.Admin, TestUsers.User.ObjectId), HttpStatusCode.OK);

        var result = await RunDueLocksAsync();

        Assert.Equal(ScheduledLockRunResult.Idle, result);
        Assert.Equal(UserRows.ActiveStatus, await ReadStatusAsync(TestUsers.User.ObjectId));
    }

    [Fact]
    public async Task ScheduledLock_AllPaths_LogsContainNoReasonText()
    {
        const string scheduledReason = "Confidential dismissal reason 4711";
        const string cancelledReason = "Confidential withdrawal reason 0815";
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User, TestUsers.OtherUser);
        await ScheduleAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddMinutes(5), scheduledReason);
        var cancelled = await ScheduleOkAsync(TestUsers.Admin, TestUsers.OtherUser, clock.GetUtcNow().AddMinutes(5));
        await CancelRawAsync(TestUsers.Admin, TestUsers.OtherUser.ObjectId, cancelled.ScheduledLockId!.Value, CategoryReasonJson(cancelledReason));
        clock.Advance(TimeSpan.FromMinutes(6));
        await RunDueLocksAsync();

        AssertLogsDoNotContain(scheduledReason, cancelledReason);
    }

    [Fact]
    public async Task Runner_ETagWriteRetried_WritesOneAppliedAuditAndLocks()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(6));
        UseHost(ConflictingUserHost(clock, TestUsers.User.ObjectId, UserStatus.Locked, commitFirst: false));

        var result = await RunDueLocksAsync();

        Assert.True(result.Applied == 1, $"Run result: {result}");
        Assert.Equal(UserRows.LockedStatus, await ReadStatusAsync(TestUsers.User.ObjectId));
        Assert.Equal(1, await CountAuditAsync(AuditEventType.ScheduledLockApplied, TestUsers.User.ObjectId));
    }

    private WebApplicationFactory<Program> ConflictingUserHost(FakeTimeProvider clock, Guid userId, UserStatus status, bool commitFirst) =>
        Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
            services.Replace(ServiceDescriptor.Singleton<IUserStore>(sp => new ConflictAfterCommitUserStore(
                ActivatorUtilities.CreateInstance<TableUserStore>(sp),
                userId,
                status,
                commitFirst)));
        }));

    private WebApplicationFactory<Program> CreateLeaseHost(FakeTimeProvider clock) =>
        Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
            services.Replace(ServiceDescriptor.Singleton<IMaintenanceLeaseStore>(sp =>
                new RenewFailsAfterFirstLeaseStore(ActivatorUtilities.CreateInstance<TableMaintenanceLeaseStore>(sp))));
        }));


}
