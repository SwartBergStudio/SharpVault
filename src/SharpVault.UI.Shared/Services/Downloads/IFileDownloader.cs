// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.UI.Shared.Services.Downloads;

public interface IFileDownloader
{
    Task DownloadAsync(string fileName, string contentType, Stream content, CancellationToken cancellationToken);
}
