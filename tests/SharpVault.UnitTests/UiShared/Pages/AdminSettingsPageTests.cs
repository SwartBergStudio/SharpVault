// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using SharpVault.Dtos.Settings;
using SharpVault.UI.Shared;
using SharpVault.UI.Shared.Services;
using SharpVault.UnitTests.Support.Theme;

namespace SharpVault.UnitTests.UiShared.Pages;

public sealed class AdminSettingsPageTests : ShellTestContext
{
    public AdminSettingsPageTests()
    {
        SetRendererInfo(new RendererInfo("Server", true));
    }

    [Fact]
    public void AdminSettingsPage_RendersRealRoutedPage()
    {
        SettingsClient.GetAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(ApiResponse<OrganisationSettingsDto>.Success(new OrganisationSettingsDto { ConcurrencyToken = "unsaved" })));
        SignInAs("Admin One", isAdmin: true);
        Services.GetRequiredService<NavigationManager>().NavigateTo("admin/settings");

        var cut = Render<Routes>();

        Assert.NotNull(cut.Find("#admin-settings-heading"));
        cut.WaitForElement("#settings-save");
    }
}
