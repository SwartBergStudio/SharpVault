// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using Microsoft.Extensions.Time.Testing;
using SharpVault.Domain.Audit;
using SharpVault.Dtos;
using SharpVault.Dtos.Sharing;
using SharpVault.Dtos.Transfers;
using SharpVault.Dtos.Users;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Storage;
using SharpVault.IntegrationTests.Vault;

namespace SharpVault.IntegrationTests.ApiTests.Scheduling;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class ScheduledLockDismissalTests(ApiTestFactory factory) : ScheduledLockTestBase(factory)
{
    private const string RevokedEventType = nameof(AuditEventType.SecretShareRevoked);

    [Fact]
    public async Task Runner_DismissedSchedule_RevokesReceivedSharesAndAudits()
    {
        var secretId = await GrantSecretToOtherUserAsync();
        var clock = await StartClockAsync();
        await ScheduleCategoryOkAsync(nameof(ReasonCategoryDto.Dismissed), clock.GetUtcNow().AddMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(6));

        var result = await RunDueLocksAsync();

        Assert.Equal(1, result.Applied);
        Assert.Equal(UserRows.LockedStatus, await ReadStatusAsync(TestUsers.OtherUser.ObjectId));
        Assert.DoesNotContain(await OwnedGrantsAsync(), grant => grant.ItemId == secretId && grant.RecipientId == TestUsers.OtherUser.ObjectId);
        var revoke = Assert.Single(await RevokesForRecipientAsync(secretId));
        Assert.Equal(TestUsers.Admin.ObjectId.ToString(), revoke.GetString("ActorId"));
    }

    [Fact]
    public async Task Runner_LeftCompanySchedule_KeepsReceivedShares()
    {
        var secretId = await GrantSecretToOtherUserAsync();
        var clock = await StartClockAsync();
        await ScheduleCategoryOkAsync(nameof(ReasonCategoryDto.LeftCompany), clock.GetUtcNow().AddMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(6));

        var result = await RunDueLocksAsync();

        Assert.Equal(1, result.Applied);
        Assert.Equal(UserRows.LockedStatus, await ReadStatusAsync(TestUsers.OtherUser.ObjectId));
        Assert.Contains(await OwnedGrantsAsync(), grant => grant.ItemId == secretId && grant.RecipientId == TestUsers.OtherUser.ObjectId);
        Assert.Empty(await RevokesForRecipientAsync(secretId));
    }

    private async Task<FakeTimeProvider> StartClockAsync()
    {
        var clock = new FakeTimeProvider(ClockStart);
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User, TestUsers.OtherUser);
        UseFakeClock(clock);
        return clock;
    }

    private async Task ScheduleCategoryOkAsync(string category, DateTimeOffset lockAt)
    {
        var json = $"{{\"category\":\"{category}\",\"reason\":\"{LockReason}\",\"lockAt\":\"{lockAt.ToString("O", CultureInfo.InvariantCulture)}\"}}";
        using var response = await ScheduleRawAsync(TestUsers.Admin, TestUsers.OtherUser.ObjectId, json);
        await ExpectStatusAsync(response, HttpStatusCode.OK);
    }

    private async Task<Guid> GrantSecretToOtherUserAsync()
    {
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.User, TestUsers.OtherUser);
        await SeedVaultAsync(TestUsers.User, secretCount: 1, folderCount: 0);
        var secretId = (await ListAllSecretsAsync(TestUsers.User)).Single().Id;
        var (response, _) = await new SharingTestApi(ApiAs(TestUsers.User).Client).CreateSecretGrantAsync(
            TestUsers.User.ObjectId,
            secretId,
            new CreateShareGrantRequestDto { RecipientId = TestUsers.OtherUser.ObjectId, Permission = SharePermissionDto.View });
        Assert.True(response.IsSuccessStatusCode, $"Grant failed with {response.StatusCode}.");
        return secretId;
    }

    private async Task<IReadOnlyList<OwnedShareDto>> OwnedGrantsAsync()
    {
        var (response, page) = await ApiAs(TestUsers.User).SendAsync<OwnedSharePageDto>(HttpMethod.Get, ApiRoutes.TransferOwnedShares);
        Assert.True(response.IsSuccessStatusCode, $"Owned shares failed with {response.StatusCode}.");
        return page?.Items ?? [];
    }

    private async Task<IReadOnlyList<Azure.Data.Tables.TableEntity>> RevokesForRecipientAsync(Guid secretId)
    {
        var rows = await SecretAuditRowsAsync(TestUsers.User.ObjectId, secretId);
        return [.. rows.Where(row => row.GetString("EventType") == RevokedEventType
            && row.GetString("RecipientId") == TestUsers.OtherUser.ObjectId.ToString())];
    }
}
