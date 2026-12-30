// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net;
using Microsoft.Extensions.Time.Testing;
using SharpVault.Dtos;
using SharpVault.Dtos.Transfers;
using SharpVault.Dtos.Users;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;

namespace SharpVault.IntegrationTests.ApiTests.Scheduling;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class ScheduledLockPreviewTests(ApiTestFactory factory) : ScheduledLockTestBase(factory)
{
    [Fact]
    public async Task Preview_PendingSchedule_ReturnsSourceScheduledLockAt()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        var lockAt = clock.GetUtcNow().AddDays(1);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, lockAt);

        var preview = await PreviewOfUserAsync();

        Assert.Equal(lockAt, preview.SourceScheduledLockAt);
        Assert.Equal(UserStatusDto.Active, preview.SourceStatus);
    }

    [Fact]
    public async Task Preview_AfterScheduledLockApplied_ReturnsNullScheduledLockAt()
    {
        var clock = new FakeTimeProvider(ClockStart);
        UseFakeClock(clock);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, clock.GetUtcNow().AddMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(6));
        await RunDueLocksAsync();

        var preview = await PreviewOfUserAsync();

        Assert.Null(preview.SourceScheduledLockAt);
        Assert.Equal(UserStatusDto.Locked, preview.SourceStatus);
    }

    private async Task<TransferPreviewDto> PreviewOfUserAsync()
    {
        var (response, body) = await ApiAs(TestUsers.Admin).SendAsync<TransferPreviewDto>(
            HttpMethod.Get,
            $"{ApiRoutes.AdminTransferPreview}?sourceUserId={TestUsers.User.ObjectId:D}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return Assert.IsType<TransferPreviewDto>(body);
    }

}
