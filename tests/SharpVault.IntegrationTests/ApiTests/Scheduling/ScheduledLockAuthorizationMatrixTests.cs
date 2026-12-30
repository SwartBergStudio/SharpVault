// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Storage;
using SharpVault.IntegrationTests.Vault;

namespace SharpVault.IntegrationTests.ApiTests.Scheduling;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class ScheduledLockAuthorizationMatrixTests(ApiTestFactory factory) : ScheduledLockTestBase(factory)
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

    [Theory]
    [MemberData(nameof(AdminCallers))]
    public async Task ScheduleLock_AuthorizationMatrix_ReturnsExpectedStatusAndWritesOnlyForAdmin(CallerKind caller, HttpStatusCode expected)
    {
        await WarmUpUserAsync(TestUsers.User);
        using var client = await ArrangeCallerAsync(caller);

        var response = await new VaultTestApi(client).SendRawAsync(
            HttpMethod.Post,
            ScheduleRoute(TestUsers.User.ObjectId),
            ScheduleJson(DateTimeOffset.UtcNow.AddDays(1)),
            null);

        await ExpectStatusAsync(response, expected);
        Assert.Equal(expected == HttpStatusCode.OK ? 1 : 0, (await ListScheduleRowsAsync()).Count);
    }

    [Theory]
    [MemberData(nameof(AdminCallers))]
    public async Task CancelScheduledLock_AuthorizationMatrix_ReturnsExpectedStatusAndKeepsScheduleUnlessAdmin(CallerKind caller, HttpStatusCode expected)
    {
        await WarmUpUserAsync(TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, DateTimeOffset.UtcNow.AddDays(1));
        var scheduleId = await ScheduledIdOfAsync(TestUsers.User.ObjectId);
        using var client = await ArrangeCallerAsync(caller);

        var response = await new VaultTestApi(client).SendRawAsync(
            HttpMethod.Post,
            CancelRoute(TestUsers.User.ObjectId, scheduleId),
            CategoryReasonJson("Withdrawn by the administrator"),
            null);

        await ExpectStatusAsync(response, expected);
        var stillScheduled = (await RequireUserRowAsync(TestUsers.User.ObjectId)).GetGuid(UserColumns.ScheduledLockId);
        Assert.Equal(expected == HttpStatusCode.OK ? null : (Guid?)scheduleId, stillScheduled);
    }

    [Fact]
    public async Task ScheduleLock_AdminWithDueSchedule_Returns403AndWritesNothing()
    {
        await WarmUpUserAsync(TestUsers.User);
        await InsertDueUserAsync(TestUsers.ThirdAdmin.ObjectId, Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(-1), isAdmin: true);

        var response = await ScheduleAsync(TestUsers.ThirdAdmin, TestUsers.User, DateTimeOffset.UtcNow.AddDays(1));

        await ExpectStatusAsync(response, HttpStatusCode.Forbidden);
        Assert.Null((await RequireUserRowAsync(TestUsers.User.ObjectId)).GetGuid(UserColumns.ScheduledLockId));
    }

    [Fact]
    public async Task CancelScheduledLock_AdminWithDueSchedule_Returns403AndKeepsSchedule()
    {
        await WarmUpUserAsync(TestUsers.User);
        await ScheduleOkAsync(TestUsers.Admin, TestUsers.User, DateTimeOffset.UtcNow.AddDays(1));
        var scheduleId = await ScheduledIdOfAsync(TestUsers.User.ObjectId);
        await InsertDueUserAsync(TestUsers.ThirdAdmin.ObjectId, Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(-1), isAdmin: true);

        var response = await CancelRawAsync(TestUsers.ThirdAdmin, TestUsers.User.ObjectId, scheduleId);

        await ExpectStatusAsync(response, HttpStatusCode.Forbidden);
        Assert.Equal(scheduleId, await ScheduledIdOfAsync(TestUsers.User.ObjectId));
    }
}
