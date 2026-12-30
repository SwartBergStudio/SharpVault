// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using SharpVault.UI.Shared;
using SharpVault.Dtos.Audit;
using SharpVault.UI.Shared.Navigation;
using SharpVault.UI.Shared.Services;

namespace SharpVault.UnitTests.UiShared.Audit;

public sealed class AdminAuditPageTests : AuditUiTestContext
{
    public AdminAuditPageTests()
    {
        SetRendererInfo(new RendererInfo("Server", true));
    }

    [Fact]
    public void AdminAuditPage_RendersRealRoutedPage()
    {
        SignInAs("Admin One", isAdmin: true);
        SearchReturnsFirstPage(new AuditPageDto { Items = [Row()] });
        var userId = Guid.NewGuid();
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo(AuditRoutes.ForUser(userId).TrimStart('/'));

        var cut = Render<Routes>();

        Assert.NotNull(cut.Find("#admin-audit-heading"));
        Assert.Contains(userId.ToString("D"), cut.Find("#audit-user-filter").TextContent, StringComparison.Ordinal);
    }
}
