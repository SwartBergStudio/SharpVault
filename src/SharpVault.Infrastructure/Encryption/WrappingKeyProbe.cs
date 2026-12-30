// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Cryptography;
using SharpVault.Application.Common.Interfaces;

namespace SharpVault.Infrastructure.Encryption;

public sealed class WrappingKeyProbe(IKeyWrapProvider keyWrapProvider) : IWrappingKeyProbe
{
    public async Task<string> GetWrappingKeyIdAsync(CancellationToken cancellationToken)
    {
        var probe = GC.AllocateUninitializedArray<byte>(EnvelopeFormat.DataKeySize, pinned: true);
        try
        {
            RandomNumberGenerator.Fill(probe);
            var wrapped = await keyWrapProvider.WrapAsync(probe, cancellationToken);
            return wrapped.KeyId;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(probe);
        }
    }
}
