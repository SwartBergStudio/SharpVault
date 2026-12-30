// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using SharpVault.Dtos.Settings;
using SharpVault.UI.Shared.Components.Settings;
using SharpVault.UI.Shared.Services;
using SharpVault.UI.Shared.Services.Clients;
using SharpVault.UnitTests.Support.Theme;

namespace SharpVault.UnitTests.UiShared.Settings;

[Trait("Category", "Security")]
public sealed class OrganisationSettingsViewTests : ShellTestContext
{
    private const string Token = "W/\"datetime'2026-06-01T12%3A00%3A00.0000000Z'\"";
    private const string NewToken = "W/\"datetime'2026-06-01T12%3A05%3A00.0000000Z'\"";

    [Fact]
    public async Task OrganisationSettingsView_NotAdmin_ShowsAdministratorsOnlyWithoutApiCall()
    {
        SignInAs("User One", isAdmin: false);

        var cut = Render<OrganisationSettingsView>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#settings-forbidden")));
        Assert.Empty(cut.FindAll("#settings-save"));
        await SettingsClient.DidNotReceive().GetAsync(Arg.Any<CancellationToken>());
        await SettingsClient.DidNotReceive().UpdateAsync(Arg.Any<UpdateOrganisationSettingsRequestDto>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OrganisationSettingsView_Save_SendsConcurrencyToken()
    {
        SignInAs("Admin One", isAdmin: true);
        ReturnsSettings(Settings(Token));
        SettingsClient.UpdateAsync(Arg.Any<UpdateOrganisationSettingsRequestDto>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(ApiResponse<OrganisationSettingsDto>.Success(Settings(NewToken))));
        var cut = Render<OrganisationSettingsView>();
        cut.WaitForElement("#settings-save");

        await cut.Find("#settings-save").ClickAsync(new MouseEventArgs());

        await SettingsClient.Received(1).UpdateAsync(Arg.Any<UpdateOrganisationSettingsRequestDto>(), Token, Arg.Any<CancellationToken>());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#settings-updated")));
    }

    [Fact]
    public async Task OrganisationSettingsView_Conflict_ShowsReload()
    {
        SignInAs("Admin One", isAdmin: true);
        ReturnsSettings(Settings(Token));
        SettingsClient.UpdateAsync(Arg.Any<UpdateOrganisationSettingsRequestDto>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ApiResponse<OrganisationSettingsDto>(ApiCallStatus.Conflict, null)));
        var cut = Render<OrganisationSettingsView>();
        cut.WaitForElement("#settings-save");

        await cut.Find("#settings-save").ClickAsync(new MouseEventArgs());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#settings-reload")));
        Assert.NotEmpty(cut.FindAll("#settings-conflict"));
    }

    [Fact]
    public async Task OrganisationSettingsView_InvalidNumber_NoApiCall()
    {
        SignInAs("Admin One", isAdmin: true);
        ReturnsSettings(Settings(Token));
        var cut = Render<OrganisationSettingsView>();
        cut.WaitForElement("#settings-idle-seconds");

        await cut.Find("#settings-idle-seconds").TriggerEventAsync("oninput", new ChangeEventArgs { Value = "abc" });
        await cut.Find("#settings-save").ClickAsync(new MouseEventArgs());

        await SettingsClient.DidNotReceive().UpdateAsync(Arg.Any<UpdateOrganisationSettingsRequestDto>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    private void ReturnsSettings(OrganisationSettingsDto settings) =>
        SettingsClient.GetAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(ApiResponse<OrganisationSettingsDto>.Success(settings)));

    private static OrganisationSettingsDto Settings(string token) => new()
    {
        AllowGuests = false,
        OneTimeLinksEnabled = false,
        OneTimeLinksAvailable = true,
        OneTimeLinkMaxLifetimeMinutes = 10080,
        TransferRequestLifetimeMinutes = 10080,
        IdleLockTimeoutSeconds = 900,
        ClipboardClearSeconds = 30,
        ConcurrencyToken = token,
    };
}
