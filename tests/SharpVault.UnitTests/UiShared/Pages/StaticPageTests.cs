// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Bunit;
using Microsoft.AspNetCore.Components;
using SharpVault.UI.Shared.Pages;
using SharpVault.UnitTests.Support.Theme;

namespace SharpVault.UnitTests.UiShared.Pages;

public sealed class StaticPageTests : ShellTestContext
{
    [Fact]
    public void AccessDeniedPage_SignedIn_HidesTheStartPageLink()
    {
        Authorization.SetAuthorized(DisplayName);

        var cut = Render<AccessDenied>();

        Assert.Empty(cut.FindAll("#access-denied-home-link"));
        Assert.NotNull(cut.Find("#access-denied-heading"));
    }

    [Fact]
    [Trait("Category", "Security")]
    public void AccessDeniedPage_Rendered_ShowsNoUserData()
    {
        Authorization.SetAuthorized(DisplayName);

        var cut = Render<AccessDenied>();

        Assert.DoesNotContain(DisplayName, cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Security")]
    public void SignInErrorPage_Rendered_ShowsNoExceptionDetails()
    {
        var cut = Render<SignInError>();

        Assert.DoesNotContain("Exception", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("StackTrace", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("AADSTS", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Security")]
    public void ErrorPage_ShowsRequestIdOnlyNotExceptionText()
    {
        using var activity = new System.Diagnostics.Activity("request").Start();

        var cut = Render<Error>();

        var requestId = cut.Find("#error-request-id");
        Assert.Contains(activity.Id!, requestId.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("StackTrace", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }
}
