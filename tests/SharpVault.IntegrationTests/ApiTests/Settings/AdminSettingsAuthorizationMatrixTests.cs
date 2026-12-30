// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net;
using SharpVault.Dtos.Settings;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;

namespace SharpVault.IntegrationTests.ApiTests.Settings;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class AdminSettingsAuthorizationMatrixTests(ApiTestFactory factory) : BaseIntegrationTest(factory)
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
    public async Task AdminSettingsGet_AuthorizationMatrix_ReturnsExpectedStatus(CallerKind caller, HttpStatusCode expected)
    {
        using var client = await ArrangeCallerAsync(caller);

        using var response = await AdminSettingsApi.GetAsync(client, TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(AdminCallers))]
    public async Task AdminSettingsUpdate_AuthorizationMatrix_ReturnsExpectedStatus(CallerKind caller, HttpStatusCode expected)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await ArrangeCallerAsync(caller);
        var body = new UpdateOrganisationSettingsRequestDto
        {
            AllowGuests = false,
            OneTimeLinksEnabled = false,
            OneTimeLinkMaxLifetimeMinutes = 10080,
            TransferRequestLifetimeMinutes = 10080,
            IdleLockTimeoutSeconds = 600,
            ClipboardClearSeconds = 30,
        };

        using var response = await AdminSettingsApi.PutAsync(client, body, AdminSettingsApi.Unsaved, cancellationToken);

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.OK)
        {
            Assert.NotNull(await AdminSettingsApi.ReadRowAsync(Factory, cancellationToken));
        }
        else
        {
            Assert.Null(await AdminSettingsApi.ReadRowAsync(Factory, cancellationToken));
        }
    }
}
