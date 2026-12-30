// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net;
using Microsoft.Extensions.Time.Testing;
using SharpVault.Domain.Audit;
using SharpVault.Dtos.Transfers;
using SharpVault.Dtos.Users;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Storage;

namespace SharpVault.IntegrationTests.ApiTests.Scheduling;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class ScheduledLockTransferTests(ApiTestFactory factory) : ScheduledLockTestBase(factory)
{
    [Fact]
    public async Task CreateTransfer_SourceScheduled_Accepted()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.SecondAdmin, TestUsers.User, TestUsers.OtherUser);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddDays(1));

        var (response, transfer) = await CreateRawAsync(TestUsers.Admin, CreateBody(TestUsers.User, TestUsers.OtherUser, category: ReasonCategoryDto.LeftCompany));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(transfer);
    }

    [Fact]
    public async Task CreateTransfer_SourceActiveNoSchedule_Rejected()
    {
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.SecondAdmin, TestUsers.User, TestUsers.OtherUser);

        var (response, _) = await CreateRawAsync(TestUsers.Admin, CreateBody(TestUsers.User, TestUsers.OtherUser, category: ReasonCategoryDto.LeftCompany));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ApproveTransfer_ScheduleCancelled_Rejected()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.SecondAdmin, TestUsers.User, TestUsers.OtherUser);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddDays(1));
        var transfer = await RequestAsync(TestUsers.Admin, TestUsers.User, TestUsers.OtherUser, ReasonCategoryDto.LeftCompany);
        await CancelRawAsync(TestUsers.Admin, TestUsers.User.ObjectId, await ScheduledIdOfAsync(TestUsers.User.ObjectId));

        var (response, _) = await ApproveRawAsync(TestUsers.SecondAdmin, transfer.Id, transfer.ConcurrencyToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task TransferJob_SourceScheduledNotLocked_BlockedSourceLockPendingNothingStaged()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.SecondAdmin, TestUsers.User, TestUsers.OtherUser);
        await SeedVaultAsync(TestUsers.User, secretCount: 3, folderCount: 1);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddDays(1));
        var transfer = await RequestAsync(TestUsers.Admin, TestUsers.User, TestUsers.OtherUser, ReasonCategoryDto.LeftCompany);
        await ApproveAsync(TestUsers.SecondAdmin, transfer);

        var blocked = await RunUntilAsync(TestUsers.Admin, transfer.Id, current => current.State == TransferStateDto.Blocked);

        Assert.Equal(TransferStateDto.Blocked, blocked.State);
        Assert.Equal(TransferBlockReasonDto.SourceLockPending, blocked.BlockReason);
        Assert.Equal(0, await StagedRowCountAsync(TestUsers.User.ObjectId, transfer.Id));
        Assert.Equal(UserRows.ActiveStatus, await ReadStatusAsync(TestUsers.User.ObjectId));
    }

    [Fact]
    public async Task TransferJob_ScheduledLockApplied_ResumesAndCompletes()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.SecondAdmin, TestUsers.User, TestUsers.OtherUser);
        await SeedVaultAsync(TestUsers.User, secretCount: 3, folderCount: 1);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddMinutes(30));
        var transfer = await RequestAsync(TestUsers.Admin, TestUsers.User, TestUsers.OtherUser, ReasonCategoryDto.LeftCompany);
        await ApproveAsync(TestUsers.SecondAdmin, transfer);
        await RunUntilAsync(TestUsers.Admin, transfer.Id, current => current.State == TransferStateDto.Blocked);
        clock.Advance(TimeSpan.FromMinutes(31));
        await RunDueLocksAsync();

        var settled = await RunUntilSettledAsync(TestUsers.Admin, transfer.Id, TransferStateDto.Completed);

        Assert.Equal(TransferStateDto.Completed, settled.State);
        Assert.Equal(UserRows.LockedStatus, await ReadStatusAsync(TestUsers.User.ObjectId));
    }
    [Fact]
    public async Task TransferJob_SourceLockPendingRetriedEveryFiveMinutes_WritesOneBlockedAudit()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.SecondAdmin, TestUsers.User, TestUsers.OtherUser);
        await SeedVaultAsync(TestUsers.User, secretCount: 2, folderCount: 1);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddDays(1));
        var transfer = await RequestAsync(TestUsers.Admin, TestUsers.User, TestUsers.OtherUser, ReasonCategoryDto.LeftCompany);
        await ApproveAsync(TestUsers.SecondAdmin, transfer);
        await RunUntilAsync(TestUsers.Admin, transfer.Id, current => current.State == TransferStateDto.Blocked);

        for (var retry = 0; retry < 3; retry++)
        {
            clock.Advance(TimeSpan.FromMinutes(5));
            await Runner.RunOnceAsync(Token);
        }

        var current = await GetTransferAsync(TestUsers.Admin, transfer.Id);
        Assert.Equal(TransferBlockReasonDto.SourceLockPending, current.BlockReason);
        Assert.Equal(1, await CountTransferBlockedAuditAsync(transfer.Id));
    }

    private async Task<int> CountTransferBlockedAuditAsync(Guid transferId) =>
        (await ListAllAuditRowsAsync()).Count(row => row.GetString("EventType") == AuditEventType.TransferBlocked.ToString()
            && row["TransferId"]?.ToString() == transferId.ToString());

}
