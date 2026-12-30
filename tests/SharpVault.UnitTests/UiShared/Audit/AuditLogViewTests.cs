// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Bunit;
using Microsoft.AspNetCore.Components.Web;
using NSubstitute;
using SharpVault.Dtos.Audit;
using SharpVault.UI.Shared.Components.Audit;
using SharpVault.UI.Shared.Services;

namespace SharpVault.UnitTests.UiShared.Audit;

public sealed class AuditLogViewTests : AuditUiTestContext
{
    private const string CsvHeader = "OccurredAtUtc,EventType";
    private const string ExportFileName = "sharpvault-audit-20260301-20260307.csv";

    private static AuditExportDto Export(bool truncated = false) =>
        new()
        {
            FileName = ExportFileName,
            Csv = CsvHeader,
            RowCount = truncated ? 5000 : 0,
            IsTruncated = truncated,
            CompleteFrom = truncated ? new DateTimeOffset(2026, 3, 2, 0, 0, 0, TimeSpan.Zero) : null,
        };

    private void ReturnsExport(Task<ApiResponse<AuditExportDto>> response) =>
        Audit.ExportAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(response);

    [Fact]
    [Trait("Category", "Security")]
    public void AuditLogView_ApiSaysNotAdmin_ShowsAdministratorsOnlyWithoutCallingApi()
    {
        SignInAs("Ada Lovelace", isAdmin: false);

        var cut = Render<AuditLogView>();

        Assert.NotNull(cut.Find("#audit-forbidden"));
        Assert.Empty(cut.FindAll("#audit-table"));
        Assert.Empty(cut.FindAll("#audit-export"));
        Audit.DidNotReceiveWithAnyArgs().SearchAsync(default, default, default, default, default, Xunit.TestContext.Current.CancellationToken);
        Audit.DidNotReceiveWithAnyArgs().ExportAsync(default, default, default, default, Xunit.TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AuditLogView_LoadMore_AppendsAndHidesWhenNoToken()
    {
        SignInAs("Admin One", isAdmin: true);
        SearchReturnsFirstPage(new AuditPageDto { Items = [Row("First")], ContinuationToken = "t1" });
        SearchReturnsPageForToken("t1", new AuditPageDto { Items = [Row("Second")] });
        var cut = Render<AuditLogView>();
        Assert.Single(cut.FindAll("#audit-table tbody tr"));

        await cut.Find("#audit-load-more").ClickAsync(new MouseEventArgs());

        Assert.Equal(2, cut.FindAll("#audit-table tbody tr").Count);
        Assert.Empty(cut.FindAll("#audit-load-more"));
    }

    [Fact]
    public async Task AuditLogView_Truncated_ShowsTruncationAlert()
    {
        SignInAs("Admin One", isAdmin: true);
        SearchReturnsFirstPage(new AuditPageDto { Items = [Row()] });
        ReturnsExport(Task.FromResult(ApiResponse<AuditExportDto>.Success(Export(truncated: true))));
        var cut = Render<AuditLogView>();

        await cut.Find("#audit-export").ClickAsync(new MouseEventArgs());

        Assert.Contains("5000", cut.Find("#audit-export-truncated").TextContent, StringComparison.Ordinal);
        DownloadReceivedOnce(ExportFileName);
    }

    [Fact]
    public async Task AuditLogView_UserQuery_ShowsUserChipAndClears()
    {
        SignInAs("Admin One", isAdmin: true);
        SearchReturnsFirstPage(new AuditPageDto { Items = [Row()] });
        var userId = Guid.NewGuid();
        var cut = Render<AuditLogView>(parameters => parameters.Add(view => view.UserId, userId));
        Assert.Contains(userId.ToString("D"), cut.Find("#audit-user-filter").TextContent, StringComparison.Ordinal);

        await cut.Find("#audit-user-clear").ClickAsync(new MouseEventArgs());
        Assert.Empty(cut.FindAll("#audit-user-filter"));
        await cut.Find("#audit-search").ClickAsync(new MouseEventArgs());

        SearchReceivedWithoutUser();
    }

    [Fact]
    public void AuditLogView_FilterChangedAfterSearch_HidesLoadMore()
    {
        SignInAs("Admin One", isAdmin: true);
        SearchReturnsFirstPage(new AuditPageDto { Items = [Row()], ContinuationToken = "t1" });
        var cut = Render<AuditLogView>();
        Assert.Single(cut.FindAll("#audit-load-more"));

        cut.Find("#audit-from").Input("2026-03-02");

        Assert.Empty(cut.FindAll("#audit-load-more"));
    }

    [Fact]
    public async Task AuditLogView_InvalidDate_ShowsFieldErrorWithoutCallingApi()
    {
        SignInAs("Admin One", isAdmin: true);
        SearchReturnsFirstPage(new AuditPageDto { Items = [Row()] });
        var cut = Render<AuditLogView>();
        Audit.ClearReceivedCalls();
        const string invalidFrom = "2026-13-01";
        var expectedError = AuditDateInput.Check(invalidFrom, ToText).FromError;

        cut.Find("#audit-from").Input(invalidFrom);
        await cut.Find("#audit-search").ClickAsync(new MouseEventArgs());

        Assert.NotNull(expectedError);
        Assert.Contains(expectedError, cut.Markup, StringComparison.Ordinal);
        await Audit.DidNotReceiveWithAnyArgs().SearchAsync(default, default, default, default, default, Xunit.TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AuditLogView_ExportClickedTwice_CallsApiOnce()
    {
        SignInAs("Admin One", isAdmin: true);
        SearchReturnsFirstPage(new AuditPageDto { Items = [Row()] });
        var release = new TaskCompletionSource<ApiResponse<AuditExportDto>>(TaskCreationOptions.RunContinuationsAsynchronously);
        ReturnsExport(release.Task);
        var cut = Render<AuditLogView>();

        var firstClick = cut.Find("#audit-export").ClickAsync(new MouseEventArgs());
        await cut.Find("#audit-export").ClickAsync(new MouseEventArgs());
        release.SetResult(ApiResponse<AuditExportDto>.Success(Export()));
        await firstClick;

        ExportReceivedOnce();
    }

    [Fact]
    public void AuditLogView_EmptyPageWithToken_ShowsScanNoteAndLoadMore()
    {
        SignInAs("Admin One", isAdmin: true);
        SearchReturnsFirstPage(new AuditPageDto { ContinuationToken = "t1" });

        var cut = Render<AuditLogView>();

        Assert.NotNull(cut.Find("#audit-scan-note"));
        Assert.NotNull(cut.Find("#audit-load-more"));
    }

    private void DownloadReceivedOnce(string fileName) =>
        Downloader.Received(1).DownloadAsync(fileName, "text/csv", Arg.Any<Stream>(), Arg.Any<CancellationToken>());

    private void ExportReceivedOnce() =>
        Audit.Received(1).ExportAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());

    private void SearchReceivedWithoutUser() =>
        Audit.Received().SearchAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Is<Guid?>(id => id == null), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
}
