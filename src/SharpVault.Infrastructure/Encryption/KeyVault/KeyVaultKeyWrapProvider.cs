// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure;
using Azure.Identity;
using Azure.Security.KeyVault.Keys;
using Azure.Security.KeyVault.Keys.Cryptography;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SharpVault.Application.Common.Diagnostics;
using SharpVault.Application.Common.Exceptions;
using SharpVault.Domain.Encryption;

namespace SharpVault.Infrastructure.Encryption.KeyVault;

public sealed partial class KeyVaultKeyWrapProvider : IKeyWrapProvider
{
    public const string Algorithm = "RSA-OAEP-256";
    public static readonly TimeSpan RefreshRetryDelay = TimeSpan.FromMinutes(1);

    private const int Rsa2048WrappedLength = 256;
    private const int Rsa3072WrappedLength = 384;
    private const int Rsa4096WrappedLength = 512;
    private const int BadRequestStatus = 400;
    private const int RefreshIdle = 0;
    private const int RefreshInProgress = 1;

    private readonly IKeyVaultCryptographyClientFactory _clientFactory;
    private readonly KeyVaultKeyIdentifier _configuredKey;
    private readonly TimeProvider _timeProvider;
    private readonly KeyVaultHealthState _healthState;
    private readonly SharpVaultMetrics _metrics;
    private readonly ILogger<KeyVaultKeyWrapProvider> _logger;
    private readonly TimeSpan _refreshInterval;
    private CryptographyClient _wrapClient;
    private string? _currentKeyId;
    private long _nextRefreshAtTicks;
    private int _refreshing;

    public KeyVaultKeyWrapProvider(
        IKeyVaultCryptographyClientFactory clientFactory,
        IOptions<EncryptionOptions> options,
        TimeProvider timeProvider,
        KeyVaultHealthState healthState,
        SharpVaultMetrics metrics,
        ILogger<KeyVaultKeyWrapProvider> logger)
    {
        ArgumentNullException.ThrowIfNull(clientFactory);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(healthState);
        ArgumentNullException.ThrowIfNull(metrics);
        ArgumentNullException.ThrowIfNull(logger);

        if (!KeyVaultKeyIds.TryParseConfigured(options.Value.KeyVaultKeyId, out var configured))
        {
            throw new InvalidOperationException(EncryptionMessages.KeyVaultKeyIdInvalid);
        }

        _clientFactory = clientFactory;
        _configuredKey = configured.Value;
        _timeProvider = timeProvider;
        _healthState = healthState;
        _metrics = metrics;
        _logger = logger;
        _refreshInterval = options.Value.KeyVaultRefreshInterval;
        _wrapClient = clientFactory.GetClient(configured.Value.SourceId);
        _nextRefreshAtTicks = timeProvider.GetUtcNow().Add(_refreshInterval).UtcTicks;
    }

    public async Task<WrappedDataKey> WrapAsync(byte[] dataKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dataKey);
        if (dataKey.Length != EnvelopeFormat.DataKeySize)
        {
            throw new ArgumentException(EncryptionMessages.InvalidDataKeyLength, nameof(dataKey));
        }

        if (IsRefreshDue(_timeProvider.GetUtcNow()) && Interlocked.CompareExchange(ref _refreshing, RefreshInProgress, RefreshIdle) == RefreshIdle)
        {
            try
            {
                var refreshStartedAt = _timeProvider.GetUtcNow();
                if (IsRefreshDue(refreshStartedAt))
                {
                    return await RefreshAndWrapAsync(dataKey, refreshStartedAt, cancellationToken);
                }
            }
            finally
            {
                Volatile.Write(ref _refreshing, RefreshIdle);
            }
        }

        return await WrapWithCurrentClientAsync(dataKey, cancellationToken);
    }

    public async Task<byte[]> UnwrapAsync(WrappedDataKey wrappedKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(wrappedKey);

        if (!string.Equals(wrappedKey.Algorithm, Algorithm, StringComparison.Ordinal)
            || !KeyVaultKeyIds.IsVersionOf(wrappedKey.KeyId, _configuredKey))
        {
            throw new SecretDecryptionException(DecryptionFailureReason.KeyMismatch);
        }

        if (!IsAllowedWrappedLength(wrappedKey.Value))
        {
            throw new SecretDecryptionException(DecryptionFailureReason.MalformedWrappedKey);
        }

        var client = _clientFactory.GetClient(new Uri(wrappedKey.KeyId));

        try
        {
            var result = await client.UnwrapKeyAsync(KeyWrapAlgorithm.RsaOaep256, wrappedKey.Value, cancellationToken);
            _healthState.RecordSuccess(_timeProvider.GetUtcNow());
            return result.Key;
        }
        catch (RequestFailedException exception) when (exception.Status == BadRequestStatus)
        {
            throw new SecretDecryptionException(DecryptionFailureReason.AuthenticationFailed);
        }
        catch (Exception exception) when (IsKeyVaultOutage(exception, cancellationToken))
        {
            _healthState.RecordFailure(_timeProvider.GetUtcNow());
            throw;
        }
    }

    private static bool IsKeyVaultOutage(Exception exception, CancellationToken cancellationToken) =>
        !cancellationToken.IsCancellationRequested
        && exception is not RequestFailedException { Status: BadRequestStatus }
        && exception is RequestFailedException or HttpRequestException or AuthenticationFailedException or OperationCanceledException;

    private bool IsRefreshDue(DateTimeOffset now) => now.UtcTicks >= Interlocked.Read(ref _nextRefreshAtTicks);

    private async Task<WrappedDataKey> RefreshAndWrapAsync(byte[] dataKey, DateTimeOffset now, CancellationToken cancellationToken)
    {
        CryptographyClient candidate;
        WrapResult result;
        try
        {
            candidate = _clientFactory.CreateClient(_configuredKey.SourceId);
            result = await candidate.WrapKeyAsync(KeyWrapAlgorithm.RsaOaep256, dataKey, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogRefreshFailed(_logger, exception.GetType().Name);
            RecordRefreshFailure(now);
            return await WrapWithCurrentClientAsync(dataKey, cancellationToken);
        }

        if (!IsExpectedWrap(result))
        {
            LogRefreshFailed(_logger, nameof(InvalidOperationException));
            RecordRefreshFailure(now);
            return await WrapWithCurrentClientAsync(dataKey, cancellationToken);
        }

        AdoptCandidate(candidate, result, now);
        return ToWrappedDataKey(result);
    }

    private void AdoptCandidate(CryptographyClient candidate, WrapResult result, DateTimeOffset now)
    {
        var versionChanged = !string.Equals(Volatile.Read(ref _currentKeyId), result.KeyId, StringComparison.Ordinal);
        Volatile.Write(ref _wrapClient, candidate);
        Volatile.Write(ref _currentKeyId, result.KeyId);
        Interlocked.Exchange(ref _nextRefreshAtTicks, now.Add(_refreshInterval).UtcTicks);
        _healthState.RecordSuccess(now);

        if (versionChanged)
        {
            _metrics.KeyVaultRefreshAdopted();
            return;
        }

        _metrics.KeyVaultRefreshUnchanged();
    }

    private void RecordRefreshFailure(DateTimeOffset now)
    {
        Interlocked.Exchange(ref _nextRefreshAtTicks, now.Add(RefreshRetryDelay).UtcTicks);
        _healthState.RecordFailure(now);
        _metrics.KeyVaultRefreshFailed();
    }

    private async Task<WrappedDataKey> WrapWithCurrentClientAsync(byte[] dataKey, CancellationToken cancellationToken)
    {
        var client = Volatile.Read(ref _wrapClient);
        var result = await WrapOnClientAsync(client, dataKey, cancellationToken);

        if (!IsExpectedWrap(result))
        {
            throw new InvalidOperationException(EncryptionMessages.KeyVaultReturnedUnexpectedKey);
        }

        Volatile.Write(ref _currentKeyId, result.KeyId);
        return ToWrappedDataKey(result);
    }

    private async Task<WrapResult> WrapOnClientAsync(CryptographyClient client, byte[] dataKey, CancellationToken cancellationToken)
    {
        try
        {
            return await client.WrapKeyAsync(KeyWrapAlgorithm.RsaOaep256, dataKey, cancellationToken);
        }
        catch (Exception exception) when (IsKeyVaultOutage(exception, cancellationToken))
        {
            _healthState.RecordFailure(_timeProvider.GetUtcNow());
            throw;
        }
    }

    private bool IsExpectedWrap(WrapResult result) =>
        KeyVaultKeyIds.IsVersionOf(result.KeyId, _configuredKey) && IsAllowedWrappedLength(result.EncryptedKey);

    private static WrappedDataKey ToWrappedDataKey(WrapResult result) =>
        new(result.KeyId, Algorithm, result.EncryptedKey);

    private static bool IsAllowedWrappedLength(byte[]? value) =>
        value?.Length is Rsa2048WrappedLength or Rsa3072WrappedLength or Rsa4096WrappedLength;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Key Vault refresh failed, keeping the current key version: {ExceptionType}")]
    private static partial void LogRefreshFailed(ILogger logger, string exceptionType);
}
