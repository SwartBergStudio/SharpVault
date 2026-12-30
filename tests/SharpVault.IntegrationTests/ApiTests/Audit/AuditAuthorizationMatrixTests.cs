// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net;
using SharpVault.Domain.Audit;
using SharpVault.Dtos;
using SharpVault.Dtos.Sharing;
using SharpVault.Dtos.Vault;
using SharpVault.IntegrationTests.ApiTests.Sharing;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Vault;

namespace SharpVault.IntegrationTests.ApiTests.Audit;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class AuditAuthorizationMatrixTests(ApiTestFactory factory) : SharingFunctionalTestBase(factory)
{
    public static TheoryData<CallerKind, HttpStatusCode> AdminCallers() => new()
    {
        { CallerKind.Anonymous, HttpStatusCode.Unauthorized },
        { CallerKind.AlgNoneToken, HttpStatusCode.Unauthorized },
        { CallerKind.UnknownKeyToken, HttpStatusCode.Unauthorized },
        { CallerKind.OtherTenantUser, HttpStatusCode.Unauthorized },
        { CallerKind.AuthenticatedWithoutRole, HttpStatusCode.Forbidden },
        { CallerKind.Guest, HttpStatusCode.Forbidden },
        { CallerKind.User, HttpStatusCode.Forbidden },
        { CallerKind.LockedUser, HttpStatusCode.Forbidden },
        { CallerKind.LockedAdmin, HttpStatusCode.Forbidden },
        { CallerKind.Admin, HttpStatusCode.OK },
    };

    public static TheoryData<CallerKind, HttpStatusCode> SecretActivityCallers() => new()
    {
        { CallerKind.Anonymous, HttpStatusCode.Unauthorized },
        { CallerKind.AlgNoneToken, HttpStatusCode.Unauthorized },
        { CallerKind.UnknownKeyToken, HttpStatusCode.Unauthorized },
        { CallerKind.OtherTenantUser, HttpStatusCode.Unauthorized },
        { CallerKind.AuthenticatedWithoutRole, HttpStatusCode.Forbidden },
        { CallerKind.Guest, HttpStatusCode.Forbidden },
        { CallerKind.LockedUser, HttpStatusCode.Forbidden },
        { CallerKind.LockedAdmin, HttpStatusCode.Forbidden },
        { CallerKind.LockedRecipient, HttpStatusCode.Forbidden },
        { CallerKind.User, HttpStatusCode.OK },
        { CallerKind.OtherUser, HttpStatusCode.NotFound },
        { CallerKind.Admin, HttpStatusCode.NotFound },
        { CallerKind.ShareViewer, HttpStatusCode.NotFound },
        { CallerKind.ShareEditor, HttpStatusCode.NotFound },
        { CallerKind.ShareManager, HttpStatusCode.NotFound },
        { CallerKind.FolderViewer, HttpStatusCode.NotFound },
    };

    [Theory]
    [MemberData(nameof(AdminCallers))]
    public async Task AuditSearch_AuthorizationMatrix_ReturnsExpectedStatus(CallerKind caller, HttpStatusCode expected)
    {
        using var client = await ArrangeCallerAsync(caller);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        using var response = await AuditApi.SearchAsync(client, AuditApi.Query(today.AddDays(-6), today), Token);

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(AdminCallers))]
    public async Task AuditExport_AuthorizationMatrix_ReturnsExpectedStatus(CallerKind caller, HttpStatusCode expected)
    {
        using var client = await ArrangeCallerAsync(caller);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        using var response = await AuditApi.ExportAsync(client, AuditApi.Query(today.AddDays(-6), today), Token);

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(SecretActivityCallers))]
    public async Task SecretActivity_AuthorizationMatrix_ReturnsExpectedStatus(CallerKind caller, HttpStatusCode expected)
    {
        var secret = await ArrangeSharedSecretAsync();
        using var client = await ArrangeCallerAsync(caller);

        using var response = await AuditApi.SecretActivityAsync(client, secret.Id, null, Token);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task SecretActivity_OtherOwnersSecretId_Returns404()
    {
        await WarmUpAsync(TestUsers.OtherUser);
        var foreign = await CreateSecretAsync(ApiFor(TestUsers.OtherUser), new PlaintextMarkers());
        await WarmUpAsync(Owner);

        using var response = await AuditApi.SecretActivityAsync(ClientFor(Owner), foreign.Id, null, Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task AuditExport_GetMethod_IsNotAllowed()
    {
        using var client = ClientFor(TestUsers.Admin);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        using var response = await client.GetAsync($"{ApiRoutes.AdminAuditExport}?{AuditApi.Query(today, today)}", Token);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    [Fact]
    public async Task AuditSearch_ODataInjectionInUserId_Returns400()
    {
        using var client = ClientFor(TestUsers.Admin);

        using var response = await AuditApi.SearchAsync(
            client,
            AuditApi.Query(AuditApi.WindowStart, AuditApi.WindowEnd, userId: "x' or PartitionKey ne 'zzz"),
            Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AuditSearch_NumericEventType_Returns400()
    {
        using var client = ClientFor(TestUsers.Admin);

        using var response = await AuditApi.SearchAsync(client, AuditApi.Query(AuditApi.WindowStart, AuditApi.WindowEnd, eventTypes: "10"), Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AuditSearch_UnknownEventType_Returns400()
    {
        using var client = ClientFor(TestUsers.Admin);

        using var response = await AuditApi.SearchAsync(client, AuditApi.Query(AuditApi.WindowStart, AuditApi.WindowEnd, eventTypes: "SecretCreated,Nope"), Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AuditSearch_SixEventTypes_Returns400()
    {
        using var client = ClientFor(TestUsers.Admin);
        var six = string.Join(',', new[]
        {
            nameof(AuditEventType.SecretCreated),
            nameof(AuditEventType.SecretUpdated),
            nameof(AuditEventType.SecretMoved),
            nameof(AuditEventType.SecretDeleted),
            nameof(AuditEventType.SecretRestored),
            nameof(AuditEventType.SecretPurged),
        });

        using var response = await AuditApi.SearchAsync(client, AuditApi.Query(AuditApi.WindowStart, AuditApi.WindowEnd, eventTypes: six), Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task<SecretDto> ArrangeSharedSecretAsync()
    {
        foreach (var user in new[] { Owner, TestUsers.OtherUser, TestUsers.Admin, TestUsers.ShareViewer, TestUsers.ShareEditor, TestUsers.ShareManager, TestUsers.FolderViewer })
        {
            await WarmUpAsync(user);
        }

        var folder = await NewFolderAsync("SV-AUDIT-MATRIX");
        var secret = await NewSecretAsync(folderId: folder.Id);
        await ShareSecretAsync(secret.Id, TestUsers.ShareViewer, SharePermissionDto.View);
        await ShareSecretAsync(secret.Id, TestUsers.ShareEditor, SharePermissionDto.Edit);
        await ShareSecretAsync(secret.Id, TestUsers.ShareManager, SharePermissionDto.Manage);
        await ShareFolderAsync(folder.Id, TestUsers.FolderViewer, SharePermissionDto.View);
        await OwnerRevealValueAsync(secret.Id);
        return secret;
    }
}
