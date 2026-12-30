// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Time.Testing;
using SharpVault.IntegrationTests.ApiTests.Transfers;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;

namespace SharpVault.IntegrationTests.ApiTests.Settings;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class SettingsTransferLifetimeTests(ApiTestFactory factory) : TransferTestBase(factory)
{
    private const int StoredLifetimeMinutes = 120;
    private const int LoweredLifetimeMinutes = 60;

    private static TestUser[] Users =>
    [
        TestUsers.Admin,
        TestUsers.SecondAdmin,
        TestUsers.User,
        TestUsers.OtherUser,
    ];

    [Fact]
    public async Task CreateTransfer_UsesStoredRequestLifetime()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        UseFakeClock(clock);
        await WarmUpAllAsync(Users);
        using var admin = CreateClientFor(Host, TestTokens.Create(TestUsers.Admin));
        var current = await AdminSettingsApi.ReadAsync(admin, ct);
        var body = AdminSettingsApi.BodyFrom(current);
        body.TransferRequestLifetimeMinutes = StoredLifetimeMinutes;
        await AdminSettingsApi.SaveAsync(admin, body, current.ConcurrencyToken, ct);

        var transfer = await RequestAsync(TestUsers.Admin, TestUsers.User, TestUsers.OtherUser);

        Assert.Equal(clock.GetUtcNow() + TimeSpan.FromMinutes(StoredLifetimeMinutes), transfer.ExpiresAt);
    }

    [Fact]
    public async Task UpdateSettings_ExistingTransferKeepsExpiresAt()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        UseFakeClock(clock);
        await WarmUpAllAsync(Users);
        var transfer = await RequestAsync(TestUsers.Admin, TestUsers.User, TestUsers.OtherUser);
        using var admin = CreateClientFor(Host, TestTokens.Create(TestUsers.Admin));
        var current = await AdminSettingsApi.ReadAsync(admin, ct);
        var body = AdminSettingsApi.BodyFrom(current);
        body.TransferRequestLifetimeMinutes = LoweredLifetimeMinutes;

        await AdminSettingsApi.SaveAsync(admin, body, current.ConcurrencyToken, ct);

        var after = await GetTransferAsync(TestUsers.Admin, transfer.Id);
        Assert.Equal(transfer.ExpiresAt, after.ExpiresAt);
    }
}
