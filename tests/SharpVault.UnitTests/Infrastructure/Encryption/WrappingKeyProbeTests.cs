// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Common.Interfaces;
using SharpVault.Domain.Encryption;
using SharpVault.Infrastructure.Encryption;

namespace SharpVault.UnitTests.Infrastructure.Encryption;

public sealed class WrappingKeyProbeTests
{
    private const string KeyId = "https://kv.test/keys/kek/v2";

    [Fact]
    [Trait("Category", "Security")]
    public async Task WrappingKeyProbe_ZeroesProbeAndReturnsKeyId()
    {
        var provider = new CapturingWrapProvider(KeyId);
        var probe = new WrappingKeyProbe(provider);

        var keyId = await probe.GetWrappingKeyIdAsync(TestContext.Current.CancellationToken);

        Assert.Equal(KeyId, keyId);
        var captured = Assert.Single(provider.Captured);
        Assert.Equal(EnvelopeFormat.DataKeySize, captured.Length);
        Assert.All(captured, value => Assert.Equal(0, value));
    }

    private sealed class CapturingWrapProvider(string keyId) : IKeyWrapProvider
    {
        private readonly List<byte[]> _captured = [];

        public IReadOnlyList<byte[]> Captured => _captured;

        public Task<WrappedDataKey> WrapAsync(byte[] dataKey, CancellationToken cancellationToken)
        {
            _captured.Add(dataKey);
            return Task.FromResult(new WrappedDataKey(keyId, "test", [1, 2, 3]));
        }

        public Task<byte[]> UnwrapAsync(WrappedDataKey wrappedKey, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
