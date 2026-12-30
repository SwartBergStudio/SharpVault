// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Bunit;
using Microsoft.AspNetCore.Components.Web;
using NSubstitute;
using SharpVault.Dtos.Audit;
using SharpVault.UI.Shared.Components.Vault;
using SharpVault.UI.Shared.Services;

namespace SharpVault.UnitTests.UiShared.Audit;

public sealed class SecretActivityViewTests : AuditUiTestContext
{
    [Fact]
    public void SecretActivityView_NotFound_ShowsStatePanel()
    {
        Activity.ListAsync(Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(ApiResponse<SecretActivityPageDto>.NotFound()));

        var cut = Render<SecretActivityView>(parameters => parameters.Add(view => view.SecretId, Guid.NewGuid()));

        Assert.NotNull(cut.Find("#secret-activity-not-found"));
        Assert.Empty(cut.FindAll("#secret-activity-table"));
        Assert.Empty(cut.FindAll("#secret-activity-retry"));
    }
}
