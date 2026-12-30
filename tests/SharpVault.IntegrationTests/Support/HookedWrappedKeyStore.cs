// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Domain.Encryption;

namespace SharpVault.IntegrationTests.Support;

public sealed class HookedWrappedKeyStore(IWrappedKeyStore inner) : IWrappedKeyStore
{
    private readonly List<WrappedKeyRow> _replaced = [];

    public Func<WrappedKeyRow, Task>? BeforeReplace { get; set; }

    public IReadOnlyList<WrappedKeyRow> Replaced => [.. _replaced];

    public Task<WrappedKeyPage> ListStaleAsync(Guid ownerId, string currentKeyId, string? continuationToken, CancellationToken cancellationToken) =>
        inner.ListStaleAsync(ownerId, currentKeyId, continuationToken, cancellationToken);

    public async Task<StoreWriteResult> ReplaceWrappedKeyAsync(Guid ownerId, WrappedKeyRow row, WrappedDataKey key, CancellationToken cancellationToken)
    {
        if (BeforeReplace is { } hook)
        {
            await hook(row);
        }

        _replaced.Add(row);
        return await inner.ReplaceWrappedKeyAsync(ownerId, row, key, cancellationToken);
    }
}
