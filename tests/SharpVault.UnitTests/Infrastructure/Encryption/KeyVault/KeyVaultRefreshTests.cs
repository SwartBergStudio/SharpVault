// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Common.Diagnostics;
using System.Security.Cryptography;
using Azure;
using Azure.Security.KeyVault.Keys;
using Azure.Security.KeyVault.Keys.Cryptography;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using SharpVault.Application.Common.Exceptions;
using SharpVault.Infrastructure.Encryption;
using SharpVault.Infrastructure.Encryption.KeyVault;
using SharpVault.UnitTests.Support;
using SharpVault.UnitTests.Support.Encryption;

namespace SharpVault.UnitTests.Infrastructure.Encryption.KeyVault;

[Collection(nameof(KeyVaultRefreshTests))]
public sealed class KeyVaultRefreshTests : IDisposable
{
    private const string OtherVaultKeyId = "https://other.vault.azure.net/keys/sharpvault-kek/0123456789abcdef0123456789abcdef";
    private const int RsaWrappedLength = 256;
    private const int DataKeyLength = 32;
    private const int CandidateFailureStatus = 503;
    private const int CurrentFailureStatus = 500;
    private const int WrapsBeforeRefresh = 3;
    private const int ConcurrentWraps = 50;

    private static readonly TimeSpan RefreshInterval = TimeSpan.FromHours(1);

    private readonly FakeKeyVault _vault = new();
    private readonly ScriptedKeyVaultFactory _factory;
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly KeyVaultHealthState _health = new();
    private readonly CollectingLogger<KeyVaultKeyWrapProvider> _logger = new();

    public KeyVaultRefreshTests()
    {
        _factory = new ScriptedKeyVaultFactory(_vault);
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task Refresh_CandidateReturnsAnotherKey_KeepsTheCurrentClientAndWraps()
    {
        var pinned = _vault.CurrentKeyId;
        var provider = CreateProvider();
        _vault.Rotate();
        _time.Advance(RefreshInterval);
        _factory.CandidateWrap = (_, algorithm, _, _) =>
            Task.FromResult(CryptographyModelFactory.WrapResult(OtherVaultKeyId, new byte[RsaWrappedLength], algorithm));

        var wrapped = await provider.WrapAsync(NewDataKey(), TestContext.Current.CancellationToken);

        Assert.Equal(pinned, wrapped.KeyId);
        Assert.Equal(1, _factory.CreateCount);
        Assert.True(_health.IsFailing(_time.GetUtcNow()));
    }

    [Fact]
    public async Task Refresh_AfterInterval_NewVersionUsedWithoutRestart()
    {
        var pinned = _vault.CurrentKeyId;
        var provider = CreateProvider();
        var newVersion = _vault.Rotate();

        var beforeInterval = await provider.WrapAsync(NewDataKey(), TestContext.Current.CancellationToken);
        _time.Advance(RefreshInterval);
        var afterInterval = await provider.WrapAsync(NewDataKey(), TestContext.Current.CancellationToken);
        var afterwards = await provider.WrapAsync(NewDataKey(), TestContext.Current.CancellationToken);
        _time.Advance(RefreshInterval);
        var nextInterval = await provider.WrapAsync(NewDataKey(), TestContext.Current.CancellationToken);

        Assert.Equal(pinned, beforeInterval.KeyId);
        Assert.Equal(FakeKeyVault.VersionedKeyId(newVersion), afterInterval.KeyId);
        Assert.Equal(afterInterval.KeyId, afterwards.KeyId);
        Assert.Equal(FakeKeyVault.VersionedKeyId(newVersion), nextInterval.KeyId);
        Assert.Equal(2, _factory.CreateCount);
    }

    [Fact]
    [Trait("Category", "Performance")]
    public async Task Refresh_BeforeInterval_CreatesNoClient()
    {
        var provider = CreateProvider();
        _time.Advance(RefreshInterval - TimeSpan.FromSeconds(1));

        for (var index = 0; index < WrapsBeforeRefresh; index++)
        {
            await provider.WrapAsync(NewDataKey(), TestContext.Current.CancellationToken);
        }

        Assert.Equal(0, _factory.CreateCount);
    }

    [Fact]
    public async Task Refresh_CandidateThrows_WrapsWithTheCurrentClientAndRetriesAfterOneMinute()
    {
        var pinned = _vault.CurrentKeyId;
        var provider = CreateProvider();
        var newVersion = _vault.Rotate();
        _time.Advance(RefreshInterval);
        _factory.CandidateWrap = (_, _, _, _) =>
            Task.FromException<WrapResult>(new RequestFailedException(CandidateFailureStatus, "Key Vault is unavailable."));

        var duringOutage = await provider.WrapAsync(NewDataKey(), TestContext.Current.CancellationToken);
        var failingDuringOutage = _health.IsFailing(_time.GetUtcNow());
        _time.Advance(KeyVaultKeyWrapProvider.RefreshRetryDelay - TimeSpan.FromSeconds(1));
        await provider.WrapAsync(NewDataKey(), TestContext.Current.CancellationToken);
        var createsBeforeRetry = _factory.CreateCount;
        _time.Advance(TimeSpan.FromSeconds(1));
        _factory.CandidateWrap = null;
        var afterRetry = await provider.WrapAsync(NewDataKey(), TestContext.Current.CancellationToken);

        Assert.Equal(pinned, duringOutage.KeyId);
        Assert.True(failingDuringOutage);
        Assert.Equal(1, createsBeforeRetry);
        Assert.Equal(2, _factory.CreateCount);
        Assert.Equal(FakeKeyVault.VersionedKeyId(newVersion), afterRetry.KeyId);
        var warning = Assert.Single(_logger.Entries, entry => entry.Level == LogLevel.Warning);
        Assert.Contains(nameof(RequestFailedException), warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("unavailable", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Performance")]
    public async Task Refresh_ManyConcurrentWrapsWhenDue_CreateOneCandidate()
    {
        var token = TestContext.Current.CancellationToken;
        var pinned = _vault.CurrentKeyId;
        var provider = CreateProvider();
        var newVersion = _vault.Rotate();
        _time.Advance(RefreshInterval);
        var entered = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        _factory.CandidateWrap = async (inner, algorithm, key, cancellationToken) =>
        {
            entered.TrySetResult();
            await release.Task.WaitAsync(cancellationToken);
            return await inner.WrapKeyAsync(algorithm, key, cancellationToken);
        };

        var candidateCaller = provider.WrapAsync(NewDataKey(), token);
        await entered.Task.WaitAsync(token);
        var others = await Task.WhenAll(
            Enumerable.Range(0, ConcurrentWraps - 1).Select(_ => Task.Run(() => provider.WrapAsync(NewDataKey(), token), token)));

        Assert.False(candidateCaller.IsCompleted);
        Assert.All(others, wrapped => Assert.Equal(pinned, wrapped.KeyId));
        release.SetResult();
        var adopted = await candidateCaller;
        await provider.WrapAsync(NewDataKey(), token);

        Assert.Equal(FakeKeyVault.VersionedKeyId(newVersion), adopted.KeyId);
        Assert.Equal(1, _factory.CreateCount);
    }

    [Fact]
    public async Task Refresh_CallerCancelsDuringRefresh_CallerGetsCancellationAndNextCallerRefreshes()
    {
        var provider = CreateProvider();
        var newVersion = _vault.Rotate();
        _time.Advance(RefreshInterval);
        var entered = new TaskCompletionSource();
        _factory.CandidateWrap = async (inner, algorithm, key, cancellationToken) =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return await inner.WrapKeyAsync(algorithm, key, cancellationToken);
        };
        using var cancellation = new CancellationTokenSource();
        var cancelled = provider.WrapAsync(NewDataKey(), cancellation.Token);
        await entered.Task.WaitAsync(TestContext.Current.CancellationToken);

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        _factory.CandidateWrap = null;
        var retried = await provider.WrapAsync(NewDataKey(), TestContext.Current.CancellationToken);
        Assert.Equal(FakeKeyVault.VersionedKeyId(newVersion), retried.KeyId);
        Assert.Equal(2, _factory.CreateCount);
        Assert.False(_health.IsFailing(_time.GetUtcNow()));
    }

    [Fact]
    public async Task Refresh_CandidateAndCurrentBothFail_CallerGetsTheCurrentClientsError()
    {
        var provider = CreateProvider();
        _vault.Rotate();
        _time.Advance(RefreshInterval);
        _factory.CandidateWrap = (_, _, _, _) =>
            Task.FromException<WrapResult>(new RequestFailedException(CandidateFailureStatus, "candidate"));
        _factory.CurrentWrap = (_, _, _, _) =>
            Task.FromException<WrapResult>(new RequestFailedException(CurrentFailureStatus, "current"));

        var exception = await Assert.ThrowsAsync<RequestFailedException>(() => provider.WrapAsync(NewDataKey(), TestContext.Current.CancellationToken));

        Assert.Equal(CurrentFailureStatus, exception.Status);
        Assert.True(_health.IsFailing(_time.GetUtcNow()));
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task Unwrap_Status400_IsNotAHealthFailure()
    {
        var provider = CreateProvider();
        var wrapped = await provider.WrapAsync(NewDataKey(), TestContext.Current.CancellationToken);
        _vault.UnwrapFailureStatus = 400;

        await Assert.ThrowsAsync<SecretDecryptionException>(() => provider.UnwrapAsync(wrapped, TestContext.Current.CancellationToken));

        Assert.False(_health.IsFailing(_time.GetUtcNow()));
    }

    [Fact]
    public async Task Unwrap_Status503_RecordsHealthFailure()
    {
        var provider = CreateProvider();
        var wrapped = await provider.WrapAsync(NewDataKey(), TestContext.Current.CancellationToken);
        _vault.UnwrapFailureStatus = 503;

        await Assert.ThrowsAsync<RequestFailedException>(() => provider.UnwrapAsync(wrapped, TestContext.Current.CancellationToken));

        Assert.True(_health.IsFailing(_time.GetUtcNow()));
    }

    public void Dispose() => _vault.Dispose();

    private static byte[] NewDataKey() => RandomNumberGenerator.GetBytes(DataKeyLength);

    private KeyVaultKeyWrapProvider CreateProvider() =>
        new(_factory, Options.Create(new EncryptionOptions
        {
            Provider = KeyWrapProviderKind.KeyVault,
            KeyVaultKeyId = FakeKeyVault.VersionlessKeyId,
            KeyVaultRefreshInterval = RefreshInterval,
        }), _time, _health, new SharpVaultMetrics(new TestMeterFactory()), _logger);
}
