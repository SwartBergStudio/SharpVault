// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using SharpVault.IntegrationTests.ApiTests.Vault;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;

namespace SharpVault.IntegrationTests.ApiTests.Audit;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class AdminUsersRateLimitTests(ApiTestFactory factory) : VaultTestBase(factory)
{
    private const int AdminActionsPerMinute = 3;

    [Fact]
    public async Task AdminUsers_OverRateLimit_Returns429()
    {
        await WarmUpAsync(TestUsers.Admin);
        await using var host = Factory.WithWebHostBuilder(builder =>
            builder.UseSetting("VaultRateLimits:AdminActionsPerMinute", AdminActionsPerMinute.ToString(CultureInfo.InvariantCulture)));
        using var admin = CreateClientFor(host, TestTokens.Create(TestUsers.Admin));

        for (var call = 0; call < AdminActionsPerMinute; call++)
        {
            using var allowed = await admin.GetAsync(AdminUsersPath, Token);
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        using var limited = await admin.GetAsync(AdminUsersPath, Token);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
    }
}
