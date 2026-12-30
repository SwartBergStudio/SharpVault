// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Security.KeyVault.Keys.Cryptography;
using SharpVault.Infrastructure.Encryption.KeyVault;

namespace SharpVault.IntegrationTests.Support;

public sealed class CountingKeyVaultFactory(IKeyVaultCryptographyClientFactory inner) : IKeyVaultCryptographyClientFactory
{
    private int _calls;

    public int Calls => Volatile.Read(ref _calls);

    public CryptographyClient GetClient(Uri keyId)
    {
        Interlocked.Increment(ref _calls);
        return inner.GetClient(keyId);
    }

    public CryptographyClient CreateClient(Uri keyId)
    {
        Interlocked.Increment(ref _calls);
        return inner.CreateClient(keyId);
    }
}
