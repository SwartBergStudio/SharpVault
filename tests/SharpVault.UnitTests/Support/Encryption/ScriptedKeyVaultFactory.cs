// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Security.KeyVault.Keys.Cryptography;
using SharpVault.Infrastructure.Encryption.KeyVault;

namespace SharpVault.UnitTests.Support.Encryption;

internal delegate Task<WrapResult> WrapHook(CryptographyClient inner, KeyWrapAlgorithm algorithm, byte[] key, CancellationToken cancellationToken);

internal delegate Task<UnwrapResult> UnwrapHook(CryptographyClient inner, KeyWrapAlgorithm algorithm, byte[] encryptedKey, CancellationToken cancellationToken);

internal sealed class ScriptedKeyVaultFactory(FakeKeyVault vault) : IKeyVaultCryptographyClientFactory
{
    private int _createCount;

    public int CreateCount => Volatile.Read(ref _createCount);

    public WrapHook? CurrentWrap { get; set; }

    public WrapHook? CandidateWrap { get; set; }

    public UnwrapHook? CurrentUnwrap { get; set; }

    public CryptographyClient GetClient(Uri keyId)
    {
        var pinned = IsVersioned(keyId) ? keyId : new Uri(FakeKeyVault.VersionedKeyId(vault.CurrentVersion));
        return new ScriptedClient(this, vault.GetClient(pinned), isCandidate: false);
    }

    public CryptographyClient CreateClient(Uri keyId)
    {
        Interlocked.Increment(ref _createCount);
        return new ScriptedClient(this, vault.GetClient(keyId), isCandidate: true);
    }

    private static bool IsVersioned(Uri keyId) => keyId.AbsolutePath.Trim('/').Split('/').Length > 2;

    private sealed class ScriptedClient(ScriptedKeyVaultFactory owner, CryptographyClient inner, bool isCandidate) : CryptographyClient
    {
        public override Task<WrapResult> WrapKeyAsync(KeyWrapAlgorithm algorithm, byte[] key, CancellationToken cancellationToken = default)
        {
            var hook = isCandidate ? owner.CandidateWrap : owner.CurrentWrap;
            return hook is null
                ? inner.WrapKeyAsync(algorithm, key, cancellationToken)
                : hook(inner, algorithm, key, cancellationToken);
        }

        public override Task<UnwrapResult> UnwrapKeyAsync(KeyWrapAlgorithm algorithm, byte[] encryptedKey, CancellationToken cancellationToken = default)
        {
            var hook = isCandidate ? null : owner.CurrentUnwrap;
            return hook is null
                ? inner.UnwrapKeyAsync(algorithm, encryptedKey, cancellationToken)
                : hook(inner, algorithm, encryptedKey, cancellationToken);
        }
    }
}
