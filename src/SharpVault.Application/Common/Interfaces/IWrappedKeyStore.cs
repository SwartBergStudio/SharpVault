// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Common.Models;
using SharpVault.Domain.Encryption;

namespace SharpVault.Application.Common.Interfaces;

public interface IWrappedKeyStore
{
    Task<WrappedKeyPage> ListStaleAsync(Guid ownerId, string currentKeyId, string? continuationToken, CancellationToken cancellationToken);

    Task<StoreWriteResult> ReplaceWrappedKeyAsync(Guid ownerId, WrappedKeyRow row, WrappedDataKey key, CancellationToken cancellationToken);
}
