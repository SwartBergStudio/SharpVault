// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace SharpVault.IntegrationTests.Support;

public sealed class BreakableKeyRingProvider : IDataProtectionProvider
{
    private volatile string? _failureMessage;

    public void Break(string failureMessage) => _failureMessage = failureMessage;

    public IDataProtector CreateProtector(string purpose) => new Protector(this);

    private sealed class Protector(BreakableKeyRingProvider owner) : IDataProtector
    {
        public IDataProtector CreateProtector(string purpose) => this;

        public byte[] Protect(byte[] plaintext) => Passthrough(plaintext);

        public byte[] Unprotect(byte[] protectedData) => Passthrough(protectedData);

        private byte[] Passthrough(byte[] data)
        {
            if (owner._failureMessage is { } message)
            {
                throw new CryptographicException(message);
            }

            return data.ToArray();
        }
    }
}
