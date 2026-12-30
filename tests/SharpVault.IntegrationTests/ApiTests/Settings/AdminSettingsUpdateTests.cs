// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Dtos.Settings;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SharpVault.Dtos;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Support;

namespace SharpVault.IntegrationTests.ApiTests.Settings;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class AdminSettingsUpdateTests(ApiTestFactory factory) : ApiSecurityTestBase(factory)
{
    private const int FirstIdleSeconds = 600;
    private const int SecondIdleSeconds = 660;
    private const int ThirdIdleSeconds = 720;
    private const string SettingsChangedEvent = "SettingsChanged";
    private const string IdleColumn = "IdleLockTimeoutSeconds";
    private const int AdminActionsPerMinute = 3;

    [Fact]
    public async Task UpdateSettings_FirstSave_CreatesRowAndReturnsEtag()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = CreateClientFor(Factory, TestTokens.Create(TestUsers.Admin));
        var current = await AdminSettingsApi.ReadAsync(admin, ct);
        var body = AdminSettingsApi.BodyFrom(current);
        body.IdleLockTimeoutSeconds = IdleFor(current);

        var saved = await AdminSettingsApi.SaveAsync(admin, body, AdminSettingsApi.Unsaved, ct);

        Assert.False(string.IsNullOrEmpty(saved.ConcurrencyToken));
        Assert.NotEqual(AdminSettingsApi.Unsaved, saved.ConcurrencyToken);
        var row = await AdminSettingsApi.ReadRowAsync(Factory, ct);
        Assert.NotNull(row);
        Assert.Equal(IdleFor(current), row.GetInt32(IdleColumn));
    }

    [Fact]
    public async Task UpdateSettings_StaleToken_Returns409AndNoAudit()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = CreateClientFor(Factory, TestTokens.Create(TestUsers.Admin));
        var body = AdminSettingsApi.BodyFrom(await AdminSettingsApi.ReadAsync(admin, ct));
        var first = await AdminSettingsApi.SaveAsync(admin, WithIdle(body, FirstIdleSeconds), AdminSettingsApi.Unsaved, ct);
        await AdminSettingsApi.SaveAsync(admin, WithIdle(body, SecondIdleSeconds), first.ConcurrencyToken, ct);
        var auditBefore = (await ListAuditRowsAsync()).Count;

        using var stale = await AdminSettingsApi.PutAsync(admin, WithIdle(body, ThirdIdleSeconds), first.ConcurrencyToken, ct);

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(auditBefore, (await ListAuditRowsAsync()).Count);
    }

    [Fact]
    public async Task UpdateSettings_UnsavedTokenRowExists_Returns409()
    {
        var ct = TestContext.Current.CancellationToken;
        await AdminSettingsApi.SeedRowAsync(Factory, FirstIdleSeconds, 30, ct);
        using var admin = CreateClientFor(Factory, TestTokens.Create(TestUsers.Admin));

        using var response = await AdminSettingsApi.PutAsync(admin, WithIdle(DefaultBody(), SecondIdleSeconds), AdminSettingsApi.Unsaved, ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task UpdateSettings_MissingIfMatch_Returns400()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = CreateClientFor(Factory, TestTokens.Create(TestUsers.Admin));

        using var response = await AdminSettingsApi.PutAsync(admin, DefaultBody(), null, ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(await AdminSettingsApi.ReadRowAsync(Factory, ct));
    }

    [Fact]
    public async Task UpdateSettings_GuestAdminBlocksGuests_Returns400AndStoresNothing()
    {
        var ct = TestContext.Current.CancellationToken;
        using var allowing = Factory.WithWebHostBuilder(builder => builder.UseSetting("Tenancy:AllowGuests", "true"));
        using var guestAdmin = CreateClientFor(allowing, TestTokens.For(TestUsers.Admin).WithClaim("acct", 1).Build());

        using var response = await AdminSettingsApi.PutAsync(guestAdmin, DefaultBody(), AdminSettingsApi.Unsaved, ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(await AdminSettingsApi.ReadRowAsync(Factory, ct));
    }

    [Fact]
    public async Task UpdateSettings_EnableLinksWithoutGatewayKey_Returns400()
    {
        var ct = TestContext.Current.CancellationToken;
        using var keyless = Factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("OneTimeLinks:Enabled", "false");
            builder.UseSetting("WebGateway:Key", string.Empty);
        });
        using var admin = CreateClientFor(keyless, TestTokens.Create(TestUsers.Admin));
        var body = DefaultBody();
        body.OneTimeLinksEnabled = true;

        using var response = await AdminSettingsApi.PutAsync(admin, body, AdminSettingsApi.Unsaved, ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(await AdminSettingsApi.ReadRowAsync(Factory, ct));
    }

    [Fact]
    public async Task UpdateSettings_UpdatedByIsCallerNotBody()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = CreateClientFor(Factory, TestTokens.Create(TestUsers.Admin));
        var forged = $"{{\"allowGuests\":false,\"oneTimeLinksEnabled\":false,\"oneTimeLinkMaxLifetimeMinutes\":10080,\"transferRequestLifetimeMinutes\":10080,\"idleLockTimeoutSeconds\":{FirstIdleSeconds},\"clipboardClearSeconds\":30,\"updatedBy\":\"{TestUsers.OtherUser.ObjectId:D}\"}}";
        using var request = new HttpRequestMessage(HttpMethod.Put, ApiRoutes.AdminSettings)
        {
            Content = new StringContent(forged, Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation(AdminSettingsApi.IfMatch, AdminSettingsApi.Unsaved);

        using var rejected = await admin.SendAsync(request, ct);

        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Null(await AdminSettingsApi.ReadRowAsync(Factory, ct));
        var saved = await AdminSettingsApi.SaveAsync(admin, WithIdle(DefaultBody(), FirstIdleSeconds), AdminSettingsApi.Unsaved, ct);
        Assert.Equal(TestUsers.Admin.ObjectId, saved.UpdatedBy);
    }

    [Fact]
    public async Task UpdateSettings_NoChange_NoWriteNoAudit()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = CreateClientFor(Factory, TestTokens.Create(TestUsers.Admin));
        var current = await AdminSettingsApi.ReadAsync(admin, ct);
        var auditBefore = (await ListAuditRowsAsync()).Count;
        StorageRequests.Clear();

        using var response = await AdminSettingsApi.PutAsync(admin, AdminSettingsApi.BodyFrom(current), AdminSettingsApi.Unsaved, ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(WriteRequests());
        Assert.Equal(auditBefore, (await ListAuditRowsAsync()).Count);
        Assert.Null(await AdminSettingsApi.ReadRowAsync(Factory, ct));
    }

    [Fact]
    public async Task UpdateSettings_Success_WritesSettingsChangedWithOldAndNewValues()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = CreateClientFor(Factory, TestTokens.Create(TestUsers.Admin));
        var current = await AdminSettingsApi.ReadAsync(admin, ct);
        var newIdle = IdleFor(current);
        var expected = $"{IdleColumn}: {AdminSettingsApi.Text(current.IdleLockTimeoutSeconds)} -> {AdminSettingsApi.Text(newIdle)}";

        await AdminSettingsApi.SaveAsync(admin, WithIdle(AdminSettingsApi.BodyFrom(current), newIdle), AdminSettingsApi.Unsaved, ct);

        var row = Assert.Single(await ListAuditRowsAsync(), audit => (string?)audit["EventType"] == SettingsChangedEvent);
        Assert.Equal(expected, row.GetString("Reason"));
    }

    [Fact]
    public async Task UpdateSettings_AuditFails_Returns500ChangeStays()
    {
        var ct = TestContext.Current.CancellationToken;
        using var broken = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IAuditLog>();
            services.AddSingleton<IAuditLog, ThrowingAuditLog>();
        }));
        using var warmAdmin = CreateClientFor(Factory, TestTokens.Create(TestUsers.Admin));
        using var warmed = await AdminSettingsApi.GetAsync(warmAdmin, ct);
        using var brokenAdmin = CreateClientFor(broken, TestTokens.Create(TestUsers.Admin));

        using var response = await AdminSettingsApi.PutAsync(brokenAdmin, WithIdle(DefaultBody(), FirstIdleSeconds), AdminSettingsApi.Unsaved, ct);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        using var admin = CreateClientFor(Factory, TestTokens.Create(TestUsers.Admin));
        var current = await AdminSettingsApi.ReadAsync(admin, ct);
        Assert.Equal(FirstIdleSeconds, current.IdleLockTimeoutSeconds);
    }

    [Fact]
    public async Task AdminSettings_OverRateLimit_Returns429()
    {
        var ct = TestContext.Current.CancellationToken;
        using var host = Factory.WithWebHostBuilder(builder =>
            builder.UseSetting("VaultRateLimits:AdminActionsPerMinute", AdminActionsPerMinute.ToString(CultureInfo.InvariantCulture)));
        using var admin = CreateClientFor(host, TestTokens.Create(TestUsers.Admin));

        for (var call = 0; call < AdminActionsPerMinute; call++)
        {
            using var allowed = await AdminSettingsApi.GetAsync(admin, ct);
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        using var limited = await AdminSettingsApi.GetAsync(admin, ct);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    private static int IdleFor(OrganisationSettingsDto current) =>
        current.IdleLockTimeoutSeconds == FirstIdleSeconds ? SecondIdleSeconds : FirstIdleSeconds;

    private static UpdateOrganisationSettingsRequestDto WithIdle(UpdateOrganisationSettingsRequestDto body, int idleSeconds)
    {
        body.IdleLockTimeoutSeconds = idleSeconds;
        return body;
    }

    private static UpdateOrganisationSettingsRequestDto DefaultBody() => new()
    {
        AllowGuests = false,
        OneTimeLinksEnabled = false,
        OneTimeLinkMaxLifetimeMinutes = 10080,
        TransferRequestLifetimeMinutes = 10080,
        IdleLockTimeoutSeconds = SecondIdleSeconds,
        ClipboardClearSeconds = 30,
    };
}
