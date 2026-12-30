// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Cryptography;
using Azure;
using SharpVault.Application.Common.Exceptions;
using SharpVault.Domain.Encryption;
using SharpVault.Infrastructure.Encryption;

namespace SharpVault.IntegrationTests.Encryption;

public sealed class TwoVersionKeyWrapProvider : IKeyWrapProvider
{
    public const string OldKeyId = "https://kv.test/keys/kek/v1";
    public const string NewKeyId = "https://kv.test/keys/kek/v2";
    public const string ThirdKeyId = "https://kv.test/keys/kek/v3";
    public const string Algorithm = "test-A256GCM";

    private const int NonceSize = 12;
    private const int DataKeySize = 32;
    private const int TagSize = 16;
    private const int WrappedSize = NonceSize + DataKeySize + TagSize;
    private const int ThrottledStatus = 429;

    private static readonly byte[] OldKey = RandomNumberGenerator.GetBytes(DataKeySize);
    private static readonly byte[] NewKey = RandomNumberGenerator.GetBytes(DataKeySize);
    private static readonly byte[] ThirdKey = RandomNumberGenerator.GetBytes(DataKeySize);

    private readonly List<byte[]> _material = [];
    private readonly object _gate = new();
    private int _unwrapsAllowed = int.MaxValue;
    private int _wraps;
    private int _unwraps;

    public string CurrentKeyId { get; set; } = OldKeyId;

    public int Wraps
    {
        get
        {
            lock (_gate)
            {
                return _wraps;
            }
        }
    }

    public int Unwraps
    {
        get
        {
            lock (_gate)
            {
                return _unwraps;
            }
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _wraps = 0;
            _unwraps = 0;
            _material.Clear();
        }
    }

    public IReadOnlyList<byte[]> IssuedMaterial
    {
        get
        {
            lock (_gate)
            {
                return [.. _material];
            }
        }
    }

    public void ThrottleUnwrapsAfter(int allowedUnwraps)
    {
        lock (_gate)
        {
            _unwrapsAllowed = allowedUnwraps;
        }
    }

    public void StopThrottling() => ThrottleUnwrapsAfter(int.MaxValue);

    public Task<WrappedDataKey> WrapAsync(byte[] dataKey, CancellationToken cancellationToken)
    {
        var keyId = CurrentKeyId;
        lock (_gate)
        {
            _wraps++;
        }
        var wrapped = new byte[WrappedSize];
        RandomNumberGenerator.Fill(wrapped.AsSpan(0, NonceSize));
        using (var aesGcm = new AesGcm(KeyFor(keyId), TagSize))
        {
            aesGcm.Encrypt(
                wrapped.AsSpan(0, NonceSize),
                dataKey,
                wrapped.AsSpan(NonceSize, DataKeySize),
                wrapped.AsSpan(NonceSize + DataKeySize, TagSize));
        }

        RecordMaterial(dataKey, wrapped);
        return Task.FromResult(new WrappedDataKey(keyId, Algorithm, wrapped));
    }

    public Task<byte[]> UnwrapAsync(WrappedDataKey wrappedKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(wrappedKey);
        ThrowIfThrottled();
        if (!string.Equals(wrappedKey.Algorithm, Algorithm, StringComparison.Ordinal) || !IsKnown(wrappedKey.KeyId))
        {
            throw new SecretDecryptionException(DecryptionFailureReason.KeyMismatch);
        }

        if (wrappedKey.Value.Length != WrappedSize)
        {
            throw new SecretDecryptionException(DecryptionFailureReason.MalformedWrappedKey);
        }

        lock (_gate)
        {
            _unwraps++;
        }

        var dataKey = new byte[DataKeySize];
        try
        {
            using var aesGcm = new AesGcm(KeyFor(wrappedKey.KeyId), TagSize);
            aesGcm.Decrypt(
                wrappedKey.Value.AsSpan(0, NonceSize),
                wrappedKey.Value.AsSpan(NonceSize, DataKeySize),
                wrappedKey.Value.AsSpan(NonceSize + DataKeySize, TagSize),
                dataKey);
        }
        catch (AuthenticationTagMismatchException)
        {
            CryptographicOperations.ZeroMemory(dataKey);
            throw new SecretDecryptionException(DecryptionFailureReason.AuthenticationFailed);
        }

        return Task.FromResult(dataKey);
    }

    private static bool IsKnown(string keyId) =>
        keyId is OldKeyId or NewKeyId or ThirdKeyId;

    private static byte[] KeyFor(string keyId) => keyId switch
    {
        NewKeyId => NewKey,
        ThirdKeyId => ThirdKey,
        _ => OldKey,
    };

    private void ThrowIfThrottled()
    {
        lock (_gate)
        {
            if (_unwrapsAllowed <= 0)
            {
                throw new RequestFailedException(ThrottledStatus, "The Key Vault request was throttled.");
            }

            _unwrapsAllowed--;
        }
    }

    private void RecordMaterial(byte[] dataKey, byte[] wrapped)
    {
        lock (_gate)
        {
            _material.Add((byte[])dataKey.Clone());
            _material.Add((byte[])wrapped.Clone());
        }
    }
}
