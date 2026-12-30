// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Azure.Data.Tables;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Features.Users.Common;
using SharpVault.Application.Features.Users.Scheduling;
using SharpVault.Domain.Audit;
using SharpVault.Domain.Users;
using SharpVault.Dtos;
using SharpVault.Dtos.Users;
using SharpVault.Infrastructure.Storage;
using SharpVault.Infrastructure.Users;
using SharpVault.IntegrationTests.ApiTests.Transfers;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Storage;
using SharpVault.IntegrationTests.Vault;

namespace SharpVault.IntegrationTests.ApiTests.Scheduling;

public abstract class ScheduledLockTestBase(ApiTestFactory factory) : TransferTestBase(factory)
{
    protected const string LockReason = "Left the company on Friday";

    protected const string LeftCompany = nameof(ReasonCategoryDto.LeftCompany);

    protected static readonly DateTimeOffset ClockStart = new(2027, 1, 4, 8, 0, 0, TimeSpan.Zero);

    protected static readonly TimeSpan ClockedTtl = TimeSpan.FromSeconds(5);

    protected static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);



    protected static string ScheduleJson(DateTimeOffset lockAt, string reason = LockReason) =>
        $"{{\"category\":\"{LeftCompany}\",\"reason\":\"{reason}\",\"lockAt\":\"{lockAt.ToString("O", CultureInfo.InvariantCulture)}\"}}";

    protected static string CategoryReasonJson(string reason = LockReason) =>
        $"{{\"category\":\"{LeftCompany}\",\"reason\":\"{reason}\"}}";

    protected static string ScheduleRoute(Guid userId) => VaultTestApi.Bind(ApiRoutes.AdminUserLockSchedule, ("userId", userId));

    protected static string CancelRoute(Guid userId, Guid scheduleId) =>
        VaultTestApi.Bind(ApiRoutes.AdminUserLockScheduleCancel, ("userId", userId), ("scheduleId", scheduleId));

    protected static string LockRoute(Guid userId) => VaultTestApi.Bind(ApiRoutes.AdminUserLock, ("userId", userId));

    protected static string UnlockRoute(Guid userId) => VaultTestApi.Bind(ApiRoutes.AdminUserUnlock, ("userId", userId));

    protected async Task<HttpResponseMessage> ScheduleRawAsync(TestUser actor, Guid userId, string json) =>
        await ApiAs(actor).SendRawAsync(HttpMethod.Post, ScheduleRoute(userId), json, null);

    protected async Task<HttpResponseMessage> ScheduleAsync(TestUser actor, TestUser target, DateTimeOffset lockAt, string reason = LockReason) =>
        await ScheduleRawAsync(actor, target.ObjectId, ScheduleJson(lockAt, reason));

    protected async Task<UserSummaryDto> ScheduleOkAsync(TestUser actor, TestUser target, DateTimeOffset lockAt)
    {
        using var response = await ScheduleAsync(actor, target, lockAt);
        Assert.True(response.IsSuccessStatusCode, $"Schedule failed with {response.StatusCode}.");
        return await response.Content.ReadFromJsonAsync<UserSummaryDto>(Token)
            ?? throw new InvalidOperationException("The schedule response had no body.");
    }

    protected async Task<HttpResponseMessage> CancelRawAsync(TestUser actor, Guid userId, Guid scheduleId, string? json = null) =>
        await ApiAs(actor).SendRawAsync(HttpMethod.Post, CancelRoute(userId, scheduleId), json ?? CategoryReasonJson("Schedule withdrawn by the admin"), null);

    protected async Task<HttpResponseMessage> LockRawAsync(TestUser actor, Guid userId) =>
        await ApiAs(actor).SendRawAsync(HttpMethod.Post, LockRoute(userId), CategoryReasonJson("Locked now for the handover"), null);

    protected async Task<HttpResponseMessage> UnlockRawAsync(TestUser actor, Guid userId) =>
        await ApiAs(actor).SendRawAsync(HttpMethod.Post, UnlockRoute(userId), CategoryReasonJson("Returned to work after leave"), null);

    protected async Task<Guid> ScheduledIdOfAsync(Guid oid)
    {
        var row = await RequireUserRowAsync(oid);
        return row.GetGuid(UserColumns.ScheduledLockId)
            ?? throw new InvalidOperationException("The user row has no pending schedule.");
    }

    protected async Task<IReadOnlyList<TableEntity>> ListScheduleRowsAsync()
    {
        var rows = new List<TableEntity>();
        await foreach (var row in GetTableClient(TableNames.LockSchedules).QueryAsync<TableEntity>(cancellationToken: Token))
        {
            rows.Add(row);
        }

        return rows;
    }

    protected async Task<IReadOnlyList<TableEntity>> ListAllAuditRowsAsync()
    {
        var rows = new List<TableEntity>();
        await foreach (var row in GetAuditTable().QueryAsync<TableEntity>(cancellationToken: Token))
        {
            rows.Add(row);
        }

        return rows;
    }

    protected async Task<int> CountAuditAsync(AuditEventType eventType, Guid targetId)
    {
        var rows = await ListAllAuditRowsAsync();
        return rows.Count(row => row.GetString("EventType") == eventType.ToString()
            && row.GetString("TargetId") == targetId.ToString("D"));
    }

    protected async Task<string> ReadStatusAsync(Guid oid) => (await RequireUserRowAsync(oid)).GetString(UserColumns.Status);

    protected async Task SetScheduleRawAsync(Guid oid, Guid? scheduleId, DateTimeOffset? lockAt)
    {
        var row = await RequireUserRowAsync(oid);
        row[UserColumns.ScheduledLockId] = scheduleId;
        row[UserColumns.ScheduledLockAt] = lockAt;
        await GetUsersTable().UpdateEntityAsync(row, row.ETag, TableUpdateMode.Replace, Token);
    }

    protected async Task SetStatusRawAsync(Guid oid, string status)
    {
        var row = await RequireUserRowAsync(oid);
        row[UserColumns.Status] = status;
        await GetUsersTable().UpdateEntityAsync(row, row.ETag, TableUpdateMode.Replace, Token);
    }

    protected async Task InsertScheduleIndexRowAsync(Guid userId, Guid scheduleId, DateTimeOffset lockAt)
    {
        var entity = new TableEntity(LockScheduleKeys.PartitionKey, LockScheduleKeys.RowKey(lockAt, userId, scheduleId))
        {
            ["UserId"] = userId,
            ["ScheduleId"] = scheduleId,
            ["LockAt"] = lockAt,
            ["ScheduledBy"] = TestUsers.Admin.ObjectId,
            ["ScheduledAt"] = lockAt.AddDays(-1),
            ["Category"] = LeftCompany,
            ["Reason"] = LockReason,
        };
        await GetTableClient(TableNames.LockSchedules).AddEntityAsync(entity, Token);
    }

    protected async Task InsertDueUserAsync(Guid oid, Guid scheduleId, DateTimeOffset lockAt, bool isAdmin = false, string status = UserRows.ActiveStatus)
    {
        await InsertRawUserRowAsync(oid, new Dictionary<string, object?>
        {
            [UserColumns.DisplayName] = "Due user " + oid.ToString("N")[..6],
            [UserColumns.Status] = status,
            [UserColumns.CreatedAt] = lockAt.AddDays(-30),
            [UserColumns.LastSignInAt] = lockAt.AddDays(-1),
            [UserColumns.IsAdmin] = isAdmin,
            [UserColumns.ScheduledLockId] = scheduleId,
            [UserColumns.ScheduledLockAt] = lockAt,
        });
        await InsertScheduleIndexRowAsync(oid, scheduleId, lockAt);
    }

    protected IReadOnlyList<RecordedStorageRequest> RequestsTo(params string[] tables)
    {
        return [.. StorageRequests.Requests.Where(request => tables.Any(table => request.Path.Contains("/" + table, StringComparison.Ordinal)))];
    }

    protected IReadOnlyList<RecordedStorageRequest> WritesTo(string table) =>
        [.. StorageRequests.Requests.Where(request => request.Method != "GET" && request.Path.Contains("/" + table, StringComparison.Ordinal))];

    protected static IScheduledLockRunner RunnerOn(WebApplicationFactory<Program> host) =>
        host.Services.GetRequiredService<IScheduledLockRunner>();

    protected IScheduledLockRunner ScheduledRunner => RunnerOn(Host);

    protected async Task<ScheduledLockRunResult> RunDueLocksAsync() => await ScheduledRunner.RunOnceAsync(Token);

    protected static async Task ExpectStatusAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync(Token);
        Assert.True(response.StatusCode == expected, $"Expected {expected} but got {response.StatusCode}: {body}");
    }

    protected static void AssertNoReasonText(string body, string reason) =>
        Assert.DoesNotContain(reason, body, StringComparison.Ordinal);
}
