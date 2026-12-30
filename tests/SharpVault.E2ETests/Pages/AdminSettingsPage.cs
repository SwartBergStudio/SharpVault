// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Playwright;
using SharpVault.E2ETests.Support;

namespace SharpVault.E2ETests.Pages;

public sealed class AdminSettingsPage(IPage page) : PageObject(page)
{
    private const string HeadingId = "admin-settings-heading";
    private const string IdleId = "settings-idle-seconds";
    private const string ClipboardId = "settings-clipboard-seconds";
    private const string SaveId = "settings-save";
    private const string SavedId = "settings-updated";
    private const string NavSettingsId = "nav-admin-settings";
    private const string NavAuditId = "nav-admin-audit";
    private const string AuditRowsSelector = "#audit-table tbody tr";
    private const string SettingsChangedLabel = "Settings Changed";

    public async Task OpenFromNavAsync()
    {
        await ClickAsync(NavSettingsId);
        await ShowsAsync(HeadingId);
        await ShowsAsync(SaveId);
    }

    public Task<string> IdleSecondsAsync() => Element(IdleId).InputValueAsync();

    public Task<string> ClipboardSecondsAsync() => Element(ClipboardId).InputValueAsync();

    public Task SetIdleSecondsAsync(string seconds) => FillAsync(IdleId, seconds);

    public Task SetClipboardSecondsAsync(string seconds) => FillAsync(ClipboardId, seconds);

    public async Task SaveAsync() => await ClickAsync(SaveId);

    public Task AssertSavedAsync() => ShowsAsync(SavedId);

    public async Task OpenAuditFromNavAsync() => await ClickAsync(NavAuditId);

    public async Task AssertAuditRowAsync(string reason)
    {
        var row = Page.Locator(AuditRowsSelector)
            .Filter(new() { HasTextString = SettingsChangedLabel })
            .Filter(new() { HasTextString = reason });
        await Microsoft.Playwright.Assertions.Expect(row.First).ToBeVisibleAsync(new() { Timeout = TimeoutMilliseconds });
    }
}
