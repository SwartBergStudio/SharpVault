// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.Time.Testing;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Storage;

namespace SharpVault.IntegrationTests.ApiTests.Scheduling;

[Collection(nameof(PerformanceTestGroup))]
[Trait("Category", "Performance")]
public sealed class ScheduledLockPerformanceTests(ApiTestFactory factory) : ScheduledLockTestBase(factory)
{
    private const int AccessRequests = 50;
    private static readonly TimeSpan AccessBudget = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan AuditingAccessBudget = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan ScheduleBudget = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan IdleTickBudget = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan ApplyBudget = TimeSpan.FromMilliseconds(500);

    private FakeTimeProvider StartClockedHost()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseHost(CreateTimedFactory(clock, ClockedTtl));
        return clock;
    }

    [Fact]
    public async Task AccessCheck_PendingScheduleCached_NoStorageCalls()
    {
        var clock = StartClockedHost();
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User, TestUsers.OtherUser);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddDays(1));
        await ExpectStatusAsync(await ApiAs(TestUsers.User).SendRawAsync(HttpMethod.Get, MePath, null, null), HttpStatusCode.OK);
        StorageRequests.Clear();

        var stopwatch = Stopwatch.StartNew();
        var response = await ApiAs(TestUsers.User).SendRawAsync(HttpMethod.Get, MePath, null, null);
        stopwatch.Stop();

        await ExpectStatusAsync(response, HttpStatusCode.OK);
        Assert.True(stopwatch.Elapsed < AccessBudget, $"The cached access check took {stopwatch.Elapsed.TotalMilliseconds} ms.");
        Assert.Empty(StorageRequests.Requests);
    }

    [Fact]
    public async Task LockedUser_FiftyRequests_OneDeniedAuditInsert()
    {
        StartClockedHost();
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User, TestUsers.OtherUser, TestUsers.ShareViewer);
        await LockRawAsync(TestUsers.Admin, TestUsers.ShareViewer.ObjectId);
        await ExpectStatusAsync(await ApiAs(TestUsers.ShareViewer).SendRawAsync(HttpMethod.Get, MePath, null, null), HttpStatusCode.Forbidden);
        await LockRawAsync(TestUsers.Admin, TestUsers.User.ObjectId);
        await ExpectStatusAsync(await ApiAs(TestUsers.OtherUser).SendRawAsync(HttpMethod.Get, MePath, null, null), HttpStatusCode.OK);
        StorageRequests.Clear();
        var auditingRequest = TimeSpan.Zero;
        var slowest = TimeSpan.Zero;

        for (var request = 0; request < AccessRequests; request++)
        {
            var stopwatch = Stopwatch.StartNew();
            var response = await ApiAs(TestUsers.User).SendRawAsync(HttpMethod.Get, MePath, null, null);
            stopwatch.Stop();
            await ExpectStatusAsync(response, HttpStatusCode.Forbidden);
            if (request == 0)
            {
                auditingRequest = stopwatch.Elapsed;
            }
            else
            {
                slowest = slowest > stopwatch.Elapsed ? slowest : stopwatch.Elapsed;
            }
        }

        Assert.True(auditingRequest < AuditingAccessBudget, $"The auditing denied request took {auditingRequest.TotalMilliseconds} ms.");
        Assert.True(slowest < AccessBudget, $"The slowest non-auditing denied request took {slowest.TotalMilliseconds} ms.");
        var audits = WritesTo(TableNames.AuditLog);
        Assert.Single(audits);
        Assert.True(RequestsTo(TableNames.Users).Count(request => request.Method == "GET") <= 1);
    }

    [Fact]
    public async Task ScheduleLock_Warm_WithinBudgetAndCalls()
    {
        var clock = StartClockedHost();
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User, TestUsers.OtherUser);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.OtherUser, clock.GetUtcNow().AddDays(1));
        StorageRequests.Clear();

        var stopwatch = Stopwatch.StartNew();
        var response = await ScheduleAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddDays(1));
        stopwatch.Stop();

        await ExpectStatusAsync(response, HttpStatusCode.OK);
        Assert.True(stopwatch.Elapsed < ScheduleBudget, $"The schedule call took {stopwatch.Elapsed.TotalMilliseconds} ms.");
        var users = RequestsTo(TableNames.Users);
        Assert.Equal(2, users.Count(request => request.Method == "GET"));
        Assert.Equal(1, users.Count(request => request.Method != "GET"));
        Assert.Equal(1, WritesTo(TableNames.LockSchedules).Count(request => request.Method == "POST"));
        Assert.Equal(1, WritesTo(TableNames.AuditLog).Count(request => request.Method == "POST"));
        Assert.Empty(StorageRequests.QueriesWithoutPartitionKey());
    }

    [Fact]
    public async Task CancelScheduledLock_Warm_WithinBudgetAndCalls()
    {
        var clock = StartClockedHost();
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User, TestUsers.OtherUser);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.OtherUser, clock.GetUtcNow().AddDays(1));
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddDays(1));
        var scheduleId = await ScheduledIdOfAsync(TestUsers.User.ObjectId);
        await CancelRawAsync(TestUsers.Admin, TestUsers.OtherUser.ObjectId, await ScheduledIdOfAsync(TestUsers.OtherUser.ObjectId));
        StorageRequests.Clear();

        var stopwatch = Stopwatch.StartNew();
        var response = await CancelRawAsync(TestUsers.Admin, TestUsers.User.ObjectId, scheduleId);
        stopwatch.Stop();

        await ExpectStatusAsync(response, HttpStatusCode.OK);
        Assert.True(stopwatch.Elapsed < ScheduleBudget, $"The cancel call took {stopwatch.Elapsed.TotalMilliseconds} ms.");
        var users = RequestsTo(TableNames.Users);
        Assert.Equal(2, users.Count(request => request.Method == "GET"));
        Assert.Equal(1, users.Count(request => request.Method != "GET"));
        var index = RequestsTo(TableNames.LockSchedules);
        Assert.Equal(1, index.Count(request => request.Method == "GET"));
        Assert.Equal(1, index.Count(request => request.Method == "DELETE"));
        Assert.Equal(1, WritesTo(TableNames.AuditLog).Count(request => request.Method == "POST"));
    }

    [Fact]
    public async Task Runner_IdleTick_OneQueryNoWrites()
    {
        var clock = StartClockedHost();
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddDays(1));
        await RunDueLocksAsync();
        StorageRequests.Clear();

        var stopwatch = Stopwatch.StartNew();
        var result = await RunDueLocksAsync();
        stopwatch.Stop();

        Assert.False(result.Skipped);
        Assert.Equal(0, result.Applied);
        Assert.True(stopwatch.Elapsed < IdleTickBudget, $"The idle tick took {stopwatch.Elapsed.TotalMilliseconds} ms.");
        var request = Assert.Single(StorageRequests.Requests);
        Assert.Equal("GET", request.Method);
        Assert.True(request.IsEntityQuery);
    }

    [Fact]
    public async Task Runner_ApplyOne_WithinBudget()
    {
        var clock = StartClockedHost();
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User, TestUsers.OtherUser);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.OtherUser, clock.GetUtcNow().AddMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(6));
        await RunDueLocksAsync();
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(6));
        StorageRequests.Clear();

        var stopwatch = Stopwatch.StartNew();
        var result = await RunDueLocksAsync();
        stopwatch.Stop();

        Assert.Equal(1, result.Applied);
        Assert.True(stopwatch.Elapsed < ApplyBudget, $"The apply run took {stopwatch.Elapsed.TotalMilliseconds} ms.");
        Assert.Equal(1, RequestsTo(TableNames.LockSchedules).Count(request => request.IsEntityQuery));
        Assert.Single(WritesTo(TableNames.Users));
        Assert.Single(WritesTo(TableNames.AuditLog));
        Assert.Equal(1, WritesTo(TableNames.LockSchedules).Count(request => request.Method == "DELETE"));
    }
}
