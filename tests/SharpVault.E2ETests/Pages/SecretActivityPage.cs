// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Playwright;

namespace SharpVault.E2ETests.Pages;

public sealed class SecretActivityPage(IPage page) : PageObject(page)
{
    private const string TableId = "secret-activity-table";
    private const string RowsSelector = "#secret-activity-table tbody tr";

    public async Task AssertEntriesShownAsync()
    {
        await ShowsAsync(TableId);
        await Microsoft.Playwright.Assertions.Expect(Page.Locator(RowsSelector).First).ToBeVisibleAsync(new() { Timeout = TimeoutMilliseconds });
    }
}
