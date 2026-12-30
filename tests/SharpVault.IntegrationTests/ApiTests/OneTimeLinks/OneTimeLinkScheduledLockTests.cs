// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using Azure.Data.Tables;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using SharpVault.Application.Features.Users.Scheduling;
using SharpVault.Domain.Audit;
using SharpVault.Dtos;
using SharpVault.Dtos.OneTimeLinks;
using SharpVault.Dtos.Users;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.Infrastructure.Users;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Storage;
using SharpVault.IntegrationTests.Support;
using SharpVault.IntegrationTests.Vault;

namespace SharpVault.IntegrationTests.ApiTests.OneTimeLinks;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class OneTimeLinkScheduledLockTests(ApiTestFactory factory) : OneTimeLinkTestBase(factory)
{
    private const string LockReason = "Left the company, links end with the employment";

    private static readonly DateTimeOffset ClockStart = new(2027, 1, 4, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task OpenLink_CreatorScheduleDue_Returns404()
    {
        var secret = await NewSecretAsync();
        var clock = new FakeTimeProvider(ClockStart);
        await using var clocked = CreateTimedFactory(clock, TimeSpan.Zero);
        var linkId = await CreateLinkOnAsync(clocked, secret.Id);
        await ScheduleOnAsync(clocked, clock.GetUtcNow().AddMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(6));

        using var refused = await OpenOnAsync(clocked, clock, linkId);
        using var unknown = await OpenOnAsync(clocked, clock, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        Assert.Equal(
            NormalizedProblem(await unknown.Content.ReadAsStringAsync(Token)),
            NormalizedProblem(await refused.Content.ReadAsStringAsync(Token)));
        Assert.Equal(UserRows.ActiveStatus, (await RequireUserRowAsync(OwnerId)).GetString(UserColumns.Status));
        Assert.Empty(await AllAuditRowsAsync(AuditEventType.ScheduledLockApplied, OwnerId));
    }

    [Fact]
    public async Task OpenLink_CreatorScheduleNotYetDue_OpensTheLink()
    {
        var secret = await NewSecretAsync();
        var clock = new FakeTimeProvider(ClockStart);
        await using var clocked = CreateTimedFactory(clock, TimeSpan.Zero);
        var linkId = await CreateLinkOnAsync(clocked, secret.Id);
        await ScheduleOnAsync(clocked, clock.GetUtcNow().AddMinutes(5));

        using var opened = await OpenOnAsync(clocked, clock, linkId);

        Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
    }

    [Fact]
    public async Task Runner_DueSchedule_RevokesTheCreatorsOneTimeLinks()
    {
        var secret = await NewSecretAsync();
        var clock = new FakeTimeProvider(ClockStart);
        await using var clocked = CreateTimedFactory(clock, TimeSpan.Zero);
        var linkId = await CreateLinkOnAsync(clocked, secret.Id);
        await ScheduleOnAsync(clocked, clock.GetUtcNow().AddMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(6));

        var result = await clocked.Services.GetRequiredService<IScheduledLockRunner>().RunOnceAsync(Token);

        Assert.Equal(1, result.Applied);
        using var opened = await OpenOnAsync(clocked, clock, linkId);
        Assert.Equal(HttpStatusCode.NotFound, opened.StatusCode);
        Assert.Single(await AllAuditRowsAsync(AuditEventType.OneTimeLinkRevoked, linkId));
    }

    private static async Task<Guid> CreateLinkOnAsync(WebApplicationFactory<Program> host, Guid secretId)
    {
        var client = CreateClientFor(host, TestTokens.Create(Owner));
        using var response = await client.PostAsJsonAsync(
            SecretRoute(ApiRoutes.OneTimeLinkSecret, OwnerId, secretId),
            new CreateOneTimeLinkRequestDto { Payload = NewPayload(out _) },
            Token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<OneTimeLinkDto>(Token);
        Assert.NotNull(body);
        return body.Id;
    }

    private static async Task ScheduleOnAsync(WebApplicationFactory<Program> host, DateTimeOffset lockAt)
    {
        var json = $"{{\"category\":\"{nameof(ReasonCategoryDto.LeftCompany)}\",\"reason\":\"{LockReason}\",\"lockAt\":\"{lockAt.ToString("O", CultureInfo.InvariantCulture)}\"}}";
        using var response = await new VaultTestApi(CreateClientFor(host, TestTokens.Create(TestUsers.Admin))).SendRawAsync(
            HttpMethod.Post,
            VaultTestApi.Bind(ApiRoutes.AdminUserLockSchedule, ("userId", OwnerId)),
            json,
            null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<IReadOnlyList<TableEntity>> AllAuditRowsAsync(AuditEventType eventType, Guid id)
    {
        var needle = id.ToString("D");
        var rows = new List<TableEntity>();
        await foreach (var row in GetAuditTable().QueryAsync<TableEntity>(cancellationToken: Token))
        {
            if (row.GetString("EventType") == eventType.ToString()
                && row.Any(pair => pair.Value?.ToString()?.Contains(needle, StringComparison.OrdinalIgnoreCase) == true))
            {
                rows.Add(row);
            }
        }

        return rows;
    }

    private static async Task<HttpResponseMessage> OpenOnAsync(WebApplicationFactory<Program> host, FakeTimeProvider clock, Guid linkId)
    {
        var path = OpenRoute(linkId);
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        TestWebGateway.AddLinkOpenProof(request, path, TestAddresses.Browser, OpenAgent, clock.GetUtcNow());
        var client = CreateClientFor(host);
        return await client.SendAsync(request, Token);
    }
}
