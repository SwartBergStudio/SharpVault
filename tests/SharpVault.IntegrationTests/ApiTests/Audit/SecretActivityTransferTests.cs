// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net;
using SharpVault.Dtos.Audit;
using SharpVault.Dtos.Transfers;
using SharpVault.Dtos.Vault;
using SharpVault.IntegrationTests.ApiTests.Transfers;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;

namespace SharpVault.IntegrationTests.ApiTests.Audit;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class SecretActivityTransferTests(ApiTestFactory factory) : TransferTestBase(factory)
{
    [Fact]
    public async Task SecretActivity_AfterTransfer_TargetSeesOnlyEntriesFromTransferOn()
    {
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.SecondAdmin, TestUsers.User, TestUsers.OtherUser);
        var seeded = await SeedVaultAsync(TestUsers.User, secretCount: 1, folderCount: 0);
        var secretId = seeded.Secrets[0].Id;
        await RevealAsync(TestUsers.User, secretId, RevealFieldDto.Value);
        var transfer = await RequestAsync(TestUsers.Admin, TestUsers.User, TestUsers.OtherUser);
        await ApproveAsync(TestUsers.SecondAdmin, transfer);
        await RunUntilSettledAsync(TestUsers.Admin, transfer.Id, TransferStateDto.Completed);

        var targetPage = await AuditApi.SecretActivityPageAsync(ClientFor(TestUsers.OtherUser), secretId, null, Token);

        Assert.DoesNotContain(targetPage.Items, item => item.EventType is AuditEventTypeDto.SecretCreated or AuditEventTypeDto.SecretValueRevealed);
        Assert.NotEmpty(targetPage.Items);
    }

    [Fact]
    public async Task SecretActivity_AfterTransfer_SourceGets404()
    {
        await WarmUpAllAsync(TestUsers.Admin, TestUsers.SecondAdmin, TestUsers.User, TestUsers.OtherUser);
        var seeded = await SeedVaultAsync(TestUsers.User, secretCount: 1, folderCount: 0);
        var secretId = seeded.Secrets[0].Id;
        var transfer = await RequestAsync(TestUsers.Admin, TestUsers.User, TestUsers.OtherUser);
        await ApproveAsync(TestUsers.SecondAdmin, transfer);
        await RunUntilSettledAsync(TestUsers.Admin, transfer.Id, TransferStateDto.Completed);

        using var response = await AuditApi.SecretActivityAsync(ClientFor(TestUsers.User), secretId, null, Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
