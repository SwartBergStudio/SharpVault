// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Cryptography;
using Azure;
using Azure.Identity;
using Azure.Security.KeyVault.Keys.Cryptography;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using SharpVault.Application.Common.Diagnostics;
using SharpVault.Infrastructure.Encryption;
using SharpVault.Infrastructure.Encryption.KeyVault;
using SharpVault.UnitTests.Support.Diagnostics;
using SharpVault.UnitTests.Support.Encryption;

namespace SharpVault.UnitTests.Infrastructure.Encryption.KeyVault;

[Collection(nameof(KeyVaultOperationsTests))]
public sealed class KeyVaultOperationsTests : IDisposable
{
    private const string RefreshInstrument = "sharpvault.keyvault.refreshes";
    private const string OutcomeKey = "outcome";
    private const string Adopted = "adopted";
    private const string Unchanged = "unchanged";
    private const string Failed = "failed";
    private const int DataKeyLength = 32;
    private const int CandidateFailureStatus = 503;
    private const string ServiceUnavailable = "Key Vault is unavailable.";
    private const string TokenRefused = "The token was refused.";
    private const string TimedOut = "The request timed out.";

    private static readonly TimeSpan RefreshInterval = TimeSpan.FromHours(1);

    private readonly FakeKeyVault _vault = new();
    private readonly ScriptedKeyVaultFactory _factory;
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly KeyVaultHealthState _health = new();
    private readonly CapturingMeterFactory _meters = new();
    private readonly MetricCapture _capture;

    public KeyVaultOperationsTests()
    {
        _factory = new ScriptedKeyVaultFactory(_vault);
        _capture = new MetricCapture(_meters);
    }

    [Fact]
    public async Task Refresh_VersionChanged_CountsAdopted()
    {
        var token = TestContext.Current.CancellationToken;
        var provider = CreateProvider();
        await provider.WrapAsync(NewDataKey(), token);
        _vault.Rotate();
        _time.Advance(RefreshInterval);

        await provider.WrapAsync(NewDataKey(), token);

        Assert.Equal(1, RefreshCount(Adopted));
        Assert.Equal(0, RefreshCount(Unchanged));
        Assert.Equal(0, RefreshCount(Failed));
    }

    [Fact]
    public async Task Refresh_VersionUnchanged_CountsUnchanged()
    {
        var token = TestContext.Current.CancellationToken;
        var provider = CreateProvider();
        await provider.WrapAsync(NewDataKey(), token);
        _time.Advance(RefreshInterval);

        await provider.WrapAsync(NewDataKey(), token);

        Assert.Equal(1, RefreshCount(Unchanged));
        Assert.Equal(0, RefreshCount(Adopted));
    }

    [Fact]
    public async Task Refresh_FirstAfterNoEarlierWrap_CountsAdopted()
    {
        var token = TestContext.Current.CancellationToken;
        var provider = CreateProvider();
        _time.Advance(RefreshInterval);

        await provider.WrapAsync(NewDataKey(), token);

        Assert.Equal(1, RefreshCount(Adopted));
        Assert.Equal(0, RefreshCount(Unchanged));
    }

    [Fact]
    public async Task Refresh_CandidateFails_CountsFailed()
    {
        var token = TestContext.Current.CancellationToken;
        var provider = CreateProvider();
        await provider.WrapAsync(NewDataKey(), token);
        _time.Advance(RefreshInterval);
        _factory.CandidateWrap = (_, _, _, _) =>
            Task.FromException<WrapResult>(new RequestFailedException(CandidateFailureStatus, ServiceUnavailable));

        await provider.WrapAsync(NewDataKey(), token);

        Assert.Equal(1, RefreshCount(Failed));
        Assert.Equal(0, RefreshCount(Adopted));
    }

    [Fact]
    public async Task Unwrap_AuthenticationFailed_RecordsHealthFailureAndReachesCaller()
    {
        var token = TestContext.Current.CancellationToken;
        var provider = CreateProvider();
        var wrapped = await provider.WrapAsync(NewDataKey(), token);
        var failure = new AuthenticationFailedException(TokenRefused);
        _factory.CurrentUnwrap = (_, _, _, _) => Task.FromException<UnwrapResult>(failure);

        var thrown = await Assert.ThrowsAsync<AuthenticationFailedException>(() => provider.UnwrapAsync(wrapped, token));

        Assert.Same(failure, thrown);
        Assert.True(_health.IsFailing(_time.GetUtcNow()));
    }

    [Fact]
    public async Task Unwrap_TimeoutNotTheCallersOwn_RecordsHealthFailureAndReachesCaller()
    {
        var token = TestContext.Current.CancellationToken;
        var provider = CreateProvider();
        var wrapped = await provider.WrapAsync(NewDataKey(), token);
        var timeout = new TaskCanceledException(TimedOut);
        _factory.CurrentUnwrap = (_, _, _, _) => Task.FromException<UnwrapResult>(timeout);

        var thrown = await Assert.ThrowsAsync<TaskCanceledException>(() => provider.UnwrapAsync(wrapped, token));

        Assert.Same(timeout, thrown);
        Assert.True(_health.IsFailing(_time.GetUtcNow()));
    }

    [Fact]
    public async Task Unwrap_CallersOwnCancellation_RecordsNoHealthFailure()
    {
        var provider = CreateProvider();
        var wrapped = await provider.WrapAsync(NewDataKey(), TestContext.Current.CancellationToken);
        using var cancellation = new CancellationTokenSource();
        _factory.CurrentUnwrap = (_, _, _, cancellationToken) =>
        {
            cancellation.Cancel();
            return Task.FromException<UnwrapResult>(new OperationCanceledException(cancellationToken));
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.UnwrapAsync(wrapped, cancellation.Token));

        Assert.False(_health.IsFailing(_time.GetUtcNow()));
    }

    public void Dispose()
    {
        _capture.Dispose();
        _meters.Dispose();
        _vault.Dispose();
    }

    private static byte[] NewDataKey() => RandomNumberGenerator.GetBytes(DataKeyLength);

    private long RefreshCount(string outcome) => _capture.Sum(RefreshInstrument, MetricCapture.Tag(OutcomeKey, outcome));

    private KeyVaultKeyWrapProvider CreateProvider() =>
        new(
            _factory,
            Options.Create(new EncryptionOptions
            {
                Provider = KeyWrapProviderKind.KeyVault,
                KeyVaultKeyId = FakeKeyVault.VersionlessKeyId,
                KeyVaultRefreshInterval = RefreshInterval,
            }),
            _time,
            _health,
            new SharpVaultMetrics(_meters),
            NullLogger<KeyVaultKeyWrapProvider>.Instance);
}
