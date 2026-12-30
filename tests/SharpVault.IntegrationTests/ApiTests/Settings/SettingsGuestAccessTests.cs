// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SharpVault.Application.Common.Interfaces;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Storage;
using SharpVault.IntegrationTests.Support;

namespace SharpVault.IntegrationTests.ApiTests.Settings;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class SettingsGuestAccessTests(ApiTestFactory factory) : ApiSecurityTestBase(factory)
{
    [Fact]
    public async Task GuestSignedIn_AdminBlocksGuests_NextRequestReturns403()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = CreateClientFor(Factory, TestTokens.Create(TestUsers.Admin));
        using var guest = CreateClientFor(Factory, TestTokens.Create(TestUsers.Guest));
        var opened = await AdminSettingsApi.ReadAsync(admin, ct);
        var allowed = AdminSettingsApi.BodyFrom(opened);
        allowed.AllowGuests = true;
        await AdminSettingsApi.SaveAsync(admin, allowed, opened.ConcurrencyToken, ct);
        using (var before = await guest.GetAsync(MePath, ct))
        {
            Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        }

        var current = await AdminSettingsApi.ReadAsync(admin, ct);
        var blocked = AdminSettingsApi.BodyFrom(current);
        blocked.AllowGuests = false;
        await AdminSettingsApi.SaveAsync(admin, blocked, current.ConcurrencyToken, ct);

        using var after = await guest.GetAsync(MePath, ct);
        Assert.Equal(HttpStatusCode.Forbidden, after.StatusCode);
    }

    [Fact]
    public async Task GuestRequest_SettingsUnreadable_Returns403()
    {
        var ct = TestContext.Current.CancellationToken;
        using var broken = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ISettingsStore>();
            services.AddSingleton<ISettingsStore>(new ThrowingSettingsStore());
        }));
        using var guest = CreateClientFor(broken, TestTokens.Create(TestUsers.Guest));

        using var response = await guest.GetAsync(MePath, ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Null(await UserRows.GetAsync(GetUsersTable(), TestUsers.Guest.ObjectId, ct));
    }
}
