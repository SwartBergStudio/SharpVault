// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Cryptography;
using Azure;
using Azure.Security.KeyVault.Keys;
using Azure.Security.KeyVault.Keys.Cryptography;
using SharpVault.Infrastructure.Encryption.KeyVault;

namespace SharpVault.IntegrationTests.Encryption;

public sealed class TwoVersionKeyVault : IKeyVaultCryptographyClientFactory, IDisposable
{
    public const string KeyId = "https://kv.test/keys/kek";

    private const int RsaKeySizeBits = 2048;
    private const int BadParameterStatus = 400;
    private const int NotFoundStatus = 404;

    private readonly Lock _gate = new();
    private readonly List<(string Version, RSA Rsa)> _versions = [];

    public TwoVersionKeyVault()
    {
        Rotate();
    }

    public string CurrentVersion
    {
        get
        {
            lock (_gate)
            {
                return _versions[^1].Version;
            }
        }
    }

    public static string VersionedKeyId(string version) => $"{KeyId}/{version}";

    public string Rotate()
    {
        lock (_gate)
        {
            var version = $"v{_versions.Count + 1}";
            _versions.Add((version, RSA.Create(RsaKeySizeBits)));
            return version;
        }
    }

    public CryptographyClient GetClient(Uri keyId)
    {
        ArgumentNullException.ThrowIfNull(keyId);
        return new VaultClient(this, VersionOf(keyId) ?? CurrentVersion);
    }

    public CryptographyClient CreateClient(Uri keyId)
    {
        ArgumentNullException.ThrowIfNull(keyId);
        return new VaultClient(this, VersionOf(keyId));
    }

    public void Dispose()
    {
        lock (_gate)
        {
            foreach (var (_, rsa) in _versions)
            {
                rsa.Dispose();
            }
        }
    }

    private static string? VersionOf(Uri keyId)
    {
        var segments = keyId.AbsolutePath.Trim('/').Split('/');
        return segments.Length > 2 ? segments[2] : null;
    }

    private (string Version, RSA Rsa) Resolve(string? version)
    {
        lock (_gate)
        {
            if (version is null)
            {
                return _versions[^1];
            }

            foreach (var entry in _versions)
            {
                if (string.Equals(entry.Version, version, StringComparison.Ordinal))
                {
                    return entry;
                }
            }
        }

        throw new RequestFailedException(NotFoundStatus, "KeyNotFound");
    }

    private sealed class VaultClient(TwoVersionKeyVault vault, string? version) : CryptographyClient
    {
        public override Task<WrapResult> WrapKeyAsync(KeyWrapAlgorithm algorithm, byte[] key, CancellationToken cancellationToken = default)
        {
            var (resolved, rsa) = vault.Resolve(version);
            var encrypted = rsa.Encrypt(key, RSAEncryptionPadding.OaepSHA256);
            return Task.FromResult(CryptographyModelFactory.WrapResult(TwoVersionKeyVault.VersionedKeyId(resolved), encrypted, algorithm));
        }

        public override Task<UnwrapResult> UnwrapKeyAsync(KeyWrapAlgorithm algorithm, byte[] encryptedKey, CancellationToken cancellationToken = default)
        {
            var (resolved, rsa) = vault.Resolve(version);
            try
            {
                var key = rsa.Decrypt(encryptedKey, RSAEncryptionPadding.OaepSHA256);
                return Task.FromResult(CryptographyModelFactory.UnwrapResult(TwoVersionKeyVault.VersionedKeyId(resolved), key, algorithm));
            }
            catch (CryptographicException)
            {
                throw new RequestFailedException(BadParameterStatus, "BadParameter");
            }
        }
    }
}
