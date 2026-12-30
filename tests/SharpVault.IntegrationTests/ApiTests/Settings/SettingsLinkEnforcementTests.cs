// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using SharpVault.Dtos;
using SharpVault.Dtos.OneTimeLinks;
using SharpVault.IntegrationTests.ApiTests.OneTimeLinks;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Support;

namespace SharpVault.IntegrationTests.ApiTests.Settings;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class SettingsLinkEnforcementTests(ApiTestFactory factory) : OneTimeLinkTestBase(factory)
{
    private const int LoweredMaxLifetimeMinutes = 60;
    private const int WithinWindowMinutes = 30;
    private const int BeyondWindowMinutes = 31;

    [Fact]
    public async Task OpenLink_CreatedBeyondNewMaxLifetime_Returns404()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var timed = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
        }));
        var secret = await NewSecretAsync();
        using var owner = CallerClients.CreateFor(timed, CallerKind.User);
        using var admin = CallerClients.CreateFor(timed, CallerKind.Admin);
        var withinWindow = await CreateTimedLinkAsync(owner, secret.Id, NewPayload(out _), ct);
        var beyondWindow = await CreateTimedLinkAsync(owner, secret.Id, NewPayload(out var marker), ct);
        var current = await AdminSettingsApi.ReadAsync(admin, ct);
        var body = AdminSettingsApi.BodyFrom(current);
        body.OneTimeLinkMaxLifetimeMinutes = LoweredMaxLifetimeMinutes;
        await AdminSettingsApi.SaveAsync(admin, body, current.ConcurrencyToken, ct);

        clock.Advance(TimeSpan.FromMinutes(WithinWindowMinutes));
        using (var opened = await OpenAtAsync(timed, withinWindow, clock.GetUtcNow(), ct))
        {
            Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
        }

        clock.Advance(TimeSpan.FromMinutes(BeyondWindowMinutes));
        using var expired = await OpenAtAsync(timed, beyondWindow, clock.GetUtcNow(), ct);

        Assert.Equal(HttpStatusCode.NotFound, expired.StatusCode);
        AssertLogsDoNotContain(marker);
    }

    [Fact]
    public async Task OpenLink_DisabledBySetting_Returns404()
    {
        var ct = TestContext.Current.CancellationToken;
        var secret = await NewSecretAsync();
        var linkId = await CreateLinkAsync(secret.Id, NewPayload(out _));
        using var admin = CallerClients.CreateFor(Factory, CallerKind.Admin);
        await DisableLinksAsync(admin, ct);

        using var response = await OpenAsync(linkId);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var page = await ListLinksAsync(ct);
        Assert.Contains(page.Items, link => link.Id == linkId);
    }

    [Fact]
    public async Task UpdateSettings_DisableLinks_CreateReturns403()
    {
        var ct = TestContext.Current.CancellationToken;
        var secret = await NewSecretAsync();
        using var admin = CallerClients.CreateFor(Factory, CallerKind.Admin);
        await DisableLinksAsync(admin, ct);

        using var response = await PostCreateAsync(Owner, OwnerId, secret.Id, NewPayload(out _));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty((await ListLinksAsync(ct)).Items);
    }

    private async Task<OneTimeLinkPageDto> ListLinksAsync(CancellationToken cancellationToken)
    {
        using var response = await ClientFor(Owner).GetAsync(ApiRoutes.OneTimeLinks, cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<OneTimeLinkPageDto>(cancellationToken))!;
    }

    private static async Task DisableLinksAsync(HttpClient admin, CancellationToken cancellationToken)
    {
        var current = await AdminSettingsApi.ReadAsync(admin, cancellationToken);
        var body = AdminSettingsApi.BodyFrom(current);
        body.OneTimeLinksEnabled = false;
        await AdminSettingsApi.SaveAsync(admin, body, current.ConcurrencyToken, cancellationToken);
    }

    private static async Task<Guid> CreateTimedLinkAsync(HttpClient owner, Guid secretId, string payload, CancellationToken cancellationToken)
    {
        using var response = await owner.PostAsJsonAsync(
            SecretRoute(ApiRoutes.OneTimeLinkSecret, OwnerId, secretId),
            new CreateOneTimeLinkRequestDto { Payload = payload },
            cancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var link = await response.Content.ReadFromJsonAsync<OneTimeLinkDto>(cancellationToken);
        return link!.Id;
    }

    private static async Task<HttpResponseMessage> OpenAtAsync(WebApplicationFactory<Program> host, Guid linkId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var path = OpenRoute(linkId);
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        TestWebGateway.AddLinkOpenProof(request, path, TestAddresses.Browser, OpenAgent, at);
        using var client = CallerClients.CreateFor(host, CallerKind.Anonymous);
        return await client.SendAsync(request, cancellationToken);
    }
}
