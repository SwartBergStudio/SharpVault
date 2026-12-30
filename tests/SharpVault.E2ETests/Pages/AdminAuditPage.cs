// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Playwright;

namespace SharpVault.E2ETests.Pages;

public sealed class AdminAuditPage(IPage page) : PageObject(page)
{
    private const string HeadingId = "admin-audit-heading";
    private const string TableId = "audit-table";
    private const string ExportId = "audit-export";
    private const string RowsSelector = "#audit-table tbody tr";

    public async Task WaitForAsync() => await ShowsAsync(HeadingId);

    public async Task AssertEntriesShownAsync()
    {
        await ShowsAsync(TableId);
        await Microsoft.Playwright.Assertions.Expect(Page.Locator(RowsSelector).First).ToBeVisibleAsync(new() { Timeout = TimeoutMilliseconds });
    }

    public Task<IDownload> ExportAsync() => Page.RunAndWaitForDownloadAsync(() => ClickAsync(ExportId));
}
