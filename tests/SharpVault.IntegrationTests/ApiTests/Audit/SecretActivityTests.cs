// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net;
using SharpVault.Dtos.Audit;
using SharpVault.Dtos.Sharing;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.ApiTests.Sharing;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;

namespace SharpVault.IntegrationTests.ApiTests.Audit;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class SecretActivityTests(ApiTestFactory factory) : SharingFunctionalTestBase(factory)
{
    private const int NameChunkSize = 14;

    [Fact]
    public async Task SecretActivity_RecipientRevealAndOwnerEdit_ListedNewestFirstWithNames()
    {
        await WarmUpAsync(Owner);
        await WarmUpAsync(TestUsers.OtherUser);
        var secret = await NewSecretAsync();
        await ShareSecretAsync(secret.Id, TestUsers.OtherUser, SharePermissionDto.View);
        await RevealValueAsync(SharingFor(TestUsers.OtherUser), secret.Id);
        Require(await OwnerVault.UpdateSecretAsync(secret.Id, secret.ConcurrencyToken, EditBody("Renamed by the owner")));

        var page = await AuditApi.SecretActivityPageAsync(ClientFor(Owner), secret.Id, null, Token);

        Assert.True(page.Items.Count >= 4);
        Assert.True(page.Items.Zip(page.Items.Skip(1)).All(pair => pair.First.OccurredAt >= pair.Second.OccurredAt));
        Assert.Contains(page.Items, item => item.EventType == AuditEventTypeDto.SecretValueRevealed
            && item.ActorId == TestUsers.OtherUser.ObjectId
            && item.ActorName == TestUsers.OtherUser.DisplayName);
        Assert.Contains(page.Items, item => item.EventType == AuditEventTypeDto.SecretUpdated
            && item.ActorName == Owner.DisplayName);
        Assert.Contains(page.Items, item => item.EventType == AuditEventTypeDto.SecretShared
            && item.RecipientId == TestUsers.OtherUser.ObjectId
            && item.RecipientName == TestUsers.OtherUser.DisplayName);
    }

    [Fact]
    public async Task SecretActivity_TokenForOtherSecret_Returns400()
    {
        var first = await NewSecretAsync();
        var second = await NewSecretAsync();
        await OwnerRevealValueAsync(first.Id);
        await OwnerRevealValueAsync(second.Id);
        var firstPage = await AuditApi.SecretActivityPageAsync(ClientFor(Owner), first.Id, AuditApi.ActivityQuery(pageSize: 1), Token);
        Assert.NotNull(firstPage.ContinuationToken);

        using var response = await AuditApi.SecretActivityAsync(
            ClientFor(Owner),
            second.Id,
            AuditApi.ActivityQuery(pageSize: 1, token: firstPage.ContinuationToken),
            Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task SecretActivity_Page_UsesOnePointReadOneQueryOneNameQuery()
    {
        var secret = await NewSecretAsync();
        await OwnerRevealValueAsync(secret.Id);
        using var client = ClientFor(Owner);
        StorageRequests.Clear();

        var page = await AuditApi.SecretActivityPageAsync(client, secret.Id, null, Token);

        Assert.NotEmpty(page.Items);
        Assert.Equal(1, AuditApi.QueryCount(StorageRequests.Requests, TableNames.SecretAuditLog));
        var distinctActors = page.Items.Select(item => item.ActorId).Distinct().Count();
        Assert.True(AuditApi.QueryCount(StorageRequests.Requests, TableNames.Users) <= (distinctActors + NameChunkSize - 1) / NameChunkSize);
        AssertNoQueryWithoutPartitionKey();
    }
}
