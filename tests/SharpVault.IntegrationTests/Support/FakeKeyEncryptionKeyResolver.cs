// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Cryptography;
using Azure.Core.Cryptography;

namespace SharpVault.IntegrationTests.Support;

public sealed class FakeKeyEncryptionKeyResolver : IKeyEncryptionKeyResolver
{
    private const int WrappedKeyLength = 256;

    public IKeyEncryptionKey Resolve(string keyId, CancellationToken cancellationToken = default) =>
        new FakeKeyEncryptionKey(keyId);

    public Task<IKeyEncryptionKey> ResolveAsync(string keyId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IKeyEncryptionKey>(new FakeKeyEncryptionKey(keyId));

    private sealed class FakeKeyEncryptionKey(string keyId) : IKeyEncryptionKey
    {
        public string KeyId { get; } = keyId;

        public byte[] WrapKey(string algorithm, ReadOnlyMemory<byte> key, CancellationToken cancellationToken = default) =>
            RandomNumberGenerator.GetBytes(WrappedKeyLength);

        public Task<byte[]> WrapKeyAsync(string algorithm, ReadOnlyMemory<byte> key, CancellationToken cancellationToken = default) =>
            Task.FromResult(WrapKey(algorithm, key, cancellationToken));

        public byte[] UnwrapKey(string algorithm, ReadOnlyMemory<byte> encryptedKey, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The fake key only wraps keys.");

        public Task<byte[]> UnwrapKeyAsync(string algorithm, ReadOnlyMemory<byte> encryptedKey, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The fake key only wraps keys.");
    }
}
