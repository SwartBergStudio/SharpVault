// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net.Http.Json;
using SharpVault.Dtos.Users;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;

namespace SharpVault.IntegrationTests.ApiTests.Settings;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class SettingsMeValuesTests(ApiTestFactory factory) : ApiSecurityTestBase(factory)
{
    private const int IdleSeconds = 660;
    private const int ClipboardSeconds = 20;

    [Fact]
    public async Task Me_ReturnsStoredIdleAndClipboardValues()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = CreateClientFor(Factory, TestTokens.Create(TestUsers.Admin));
        var current = await AdminSettingsApi.ReadAsync(admin, ct);
        var body = AdminSettingsApi.BodyFrom(current);
        body.IdleLockTimeoutSeconds = IdleSeconds;
        body.ClipboardClearSeconds = ClipboardSeconds;
        await AdminSettingsApi.SaveAsync(admin, body, current.ConcurrencyToken, ct);
        using var user = CreateClientFor(Factory, TestTokens.Create(TestUsers.User));

        var me = await user.GetFromJsonAsync<CurrentUserDto>(MePath, ct);

        Assert.Equal(IdleSeconds, me!.IdleLockTimeoutSeconds);
        Assert.Equal(ClipboardSeconds, me.ClipboardClearSeconds);
    }

    [Fact]
    public async Task Me_NothingStored_ReturnsNullTimeouts()
    {
        var ct = TestContext.Current.CancellationToken;
        using var user = CreateClientFor(Factory, TestTokens.Create(TestUsers.User));

        var me = await user.GetFromJsonAsync<CurrentUserDto>(MePath, ct);

        Assert.Null(me!.IdleLockTimeoutSeconds);
        Assert.Null(me.ClipboardClearSeconds);
    }
}
