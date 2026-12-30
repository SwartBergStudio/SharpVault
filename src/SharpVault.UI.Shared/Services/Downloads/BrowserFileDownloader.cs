// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.JSInterop;

namespace SharpVault.UI.Shared.Services.Downloads;

public sealed class BrowserFileDownloader(IJSRuntime jsRuntime) : IFileDownloader, IAsyncDisposable
{
    public const string ModulePath = "./_content/SharpVault.UI.Shared/js/file-download.js";

    private const string DownloadFunction = "downloadFile";

    private IJSObjectReference? _module;

    public async Task DownloadAsync(string fileName, string contentType, Stream content, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(content);

        var module = await ModuleAsync(cancellationToken);
        using var streamReference = new DotNetStreamReference(content, leaveOpen: true);
        await module.InvokeVoidAsync(DownloadFunction, cancellationToken, fileName, contentType, streamReference);
    }

    public async ValueTask DisposeAsync()
    {
        if (_module is null)
        {
            return;
        }

        try
        {
            await _module.DisposeAsync();
        }
        catch (JSDisconnectedException)
        {
        }

        _module = null;
    }

    private async ValueTask<IJSObjectReference> ModuleAsync(CancellationToken cancellationToken) =>
        _module ??= await jsRuntime.InvokeAsync<IJSObjectReference>("import", cancellationToken, ModulePath);
}
