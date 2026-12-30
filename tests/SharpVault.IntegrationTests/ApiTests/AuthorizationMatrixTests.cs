// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net;
using SharpVault.Domain.Audit;
using SharpVault.IntegrationTests.ApiTests.Audit;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Storage;
using SharpVault.IntegrationTests.Support;

namespace SharpVault.IntegrationTests.ApiTests;

/// <summary>
/// TEN-2, TEN-3, TEN-4 and LCK-1: every caller against every endpoint with the exact status.
/// </summary>
[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class AuthorizationMatrixTests(ApiTestFactory factory) : ApiSecurityTestBase(factory)
{
    private const string AuditEventTypeColumn = "EventType";

    private static readonly string[] AnonymousPaths = ["/health", "/alive", "/openapi/v1.json"];

    private static readonly string[] ProtectedPaths = [MePath, AdminUsersPath];

    private static readonly CallerKind[] DeniedBeforeTheGate =
    [
        CallerKind.Anonymous,
        CallerKind.AlgNoneToken,
        CallerKind.UnknownKeyToken,
        CallerKind.OtherTenantUser,
        CallerKind.Guest,
        CallerKind.AuthenticatedWithoutRole,
    ];

    private static readonly CallerKind[] Locked = [CallerKind.LockedUser, CallerKind.LockedAdmin];

    private static readonly (CallerKind Caller, HttpStatusCode Me, HttpStatusCode AdminUsers)[] ProtectedRows =
    [
        (CallerKind.Anonymous, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized),
        (CallerKind.AlgNoneToken, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized),
        (CallerKind.UnknownKeyToken, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized),
        (CallerKind.OtherTenantUser, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized),
        (CallerKind.Guest, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden),
        (CallerKind.AuthenticatedWithoutRole, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden),
        (CallerKind.User, HttpStatusCode.OK, HttpStatusCode.Forbidden),
        (CallerKind.Admin, HttpStatusCode.OK, HttpStatusCode.OK),
        (CallerKind.LockedUser, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden),
        (CallerKind.LockedAdmin, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden),
    ];

    public static TheoryData<string, string, CallerKind, HttpStatusCode> Matrix()
    {
        var data = new TheoryData<string, string, CallerKind, HttpStatusCode>();
        foreach (var row in ProtectedRows)
        {
            data.Add("GET", MePath, row.Caller, row.Me);
            data.Add("GET", AdminUsersPath, row.Caller, row.AdminUsers);
        }

        return data;
    }

    public static TheoryData<CallerKind, string> DeniedCallersAndPaths()
    {
        var data = new TheoryData<CallerKind, string>();
        foreach (var caller in DeniedBeforeTheGate)
        {
            foreach (var path in ProtectedPaths)
            {
                data.Add(caller, path);
            }
        }

        return data;
    }

    public static TheoryData<CallerKind, string> LockedCallersAndPaths()
    {
        var data = new TheoryData<CallerKind, string>();
        foreach (var caller in Locked)
        {
            foreach (var path in ProtectedPaths)
            {
                data.Add(caller, path);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public async Task AuthorizationMatrix_EveryEndpointAndCaller_ReturnsExpectedStatus(
        string method,
        string path,
        CallerKind caller,
        HttpStatusCode expected)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await ArrangeCallerAsync(caller);
        StorageRequests.Clear();

        var response = await client.SendAsync(method, path, cancellationToken);

        Assert.Equal(expected, response.StatusCode);
        AssertStorageFootprint(caller, path, expected);
        AssertNoQueryWithoutPartitionKey();
    }

    [Theory]
    [MemberData(nameof(DeniedCallersAndPaths))]
    public async Task DeniedCallers_AnyEndpoint_MakeNoStorageCalls(CallerKind caller, string path)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await ArrangeCallerAsync(caller);
        StorageRequests.Clear();

        var response = await client.GetAsync(path, cancellationToken);

        Assert.True(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, $"Unexpected status {response.StatusCode}.");
        AssertDeniedFootprint(caller);
    }

    [Theory]
    [MemberData(nameof(LockedCallersAndPaths))]
    public async Task LockedCallers_AnyEndpoint_ReadTheirOwnRowOnlyAndWriteNothing(CallerKind caller, string path)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await ArrangeCallerAsync(caller);
        var user = CallerClients.UserFor(caller)!;
        var before = await RequireUserRowAsync(user.ObjectId);
        StorageRequests.Clear();

        var response = await client.GetAsync(path, cancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        if (ReachesTheGate(caller, path))
        {
            var read = Assert.Single(StorageRequests.Requests, request => request.Method == "GET");
            Assert.Contains(user.ObjectId.ToString("D"), read.Path, StringComparison.Ordinal);
            Assert.False(read.IsEntityQuery);
            var writes = WriteRequests();
            Assert.InRange(writes.Count, 0, 1);
            Assert.Equal(writes.Count, AuditApi.AuditTableRequests(writes).Count);
        }
        else
        {
            Assert.Equal(0, StorageRequests.Count);
        }

        var after = await RequireUserRowAsync(user.ObjectId);
        Assert.Equal(before.ETag, after.ETag);
        var deniedRows = await ListAuditRowsAsync();
        Assert.InRange(deniedRows.Count, 0, 1);
        Assert.All(deniedRows, row => Assert.Equal(nameof(AuditEventType.LockedUserDenied), row[AuditEventTypeColumn]));

        using var repeat = await client.GetAsync(path, cancellationToken);
        Assert.Equal(deniedRows.Count, (await ListAuditRowsAsync()).Count);
    }

    [Theory]
    [InlineData(CallerKind.User)]
    [InlineData(CallerKind.Admin)]
    [InlineData(CallerKind.LockedUser)]
    [InlineData(CallerKind.Guest)]
    [InlineData(CallerKind.Anonymous)]
    public async Task AnonymousEndpoints_AnyCaller_NeverTouchUsersOrAuditTables(CallerKind caller)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await ArrangeCallerAsync(caller);
        StorageRequests.Clear();

        foreach (var path in AnonymousPaths)
        {
            var response = await client.GetAsync(path, cancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Empty(UserAndAuditRequests());
    }

    private void AssertDeniedFootprint(CallerKind caller)
    {
        if (caller == CallerKind.Guest)
        {
            SettingsReadAssertions.AssertOnlySettingsReads(StorageRequests.Requests);
            return;
        }

        Assert.Equal(0, StorageRequests.Count);
    }

    private void AssertStorageFootprint(CallerKind caller, string path, HttpStatusCode status)
    {
        if (AnonymousPaths.Contains(path))
        {
            Assert.Empty(UserAndAuditRequests());
            return;
        }

        if (Locked.Contains(caller) && !ReachesTheGate(caller, path))
        {
            Assert.Equal(0, StorageRequests.Count);
            return;
        }

        if (Locked.Contains(caller))
        {
            var read = Assert.Single(StorageRequests.Requests, request => request.Method == "GET");
            Assert.False(read.IsEntityQuery);
            Assert.InRange(WriteRequests().Count, 0, 1);
            Assert.Equal(WriteRequests().Count, AuditApi.AuditTableRequests(WriteRequests()).Count);
            return;
        }

        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            AssertDeniedFootprint(caller);
        }
    }

    private static bool ReachesTheGate(CallerKind caller, string path) =>
        caller != CallerKind.LockedUser || path != AdminUsersPath;
}
