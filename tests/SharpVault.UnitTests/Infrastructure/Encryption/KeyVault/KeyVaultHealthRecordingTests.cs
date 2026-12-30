// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Cryptography;
using Azure;
using Azure.Security.KeyVault.Keys.Cryptography;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using SharpVault.Application.Common.Diagnostics;
using SharpVault.Domain.Encryption;
using SharpVault.Infrastructure.Encryption;
using SharpVault.Infrastructure.Encryption.KeyVault;
using SharpVault.UnitTests.Support;
using SharpVault.UnitTests.Support.Encryption;

namespace SharpVault.UnitTests.Infrastructure.Encryption.KeyVault;

[Collection(nameof(KeyVaultHealthRecordingTests))]
public sealed class KeyVaultHealthRecordingTests : IDisposable
{
    private const int ServiceUnavailableStatus = 503;
    private const int BadRequestStatus = 400;
    private const int DataKeyLength = 32;

    private static readonly TimeSpan RefreshInterval = TimeSpan.FromHours(1);

    private readonly FakeKeyVault _vault = new();
    private readonly ScriptedKeyVaultFactory _factory;
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly KeyVaultHealthState _health = new();

    public KeyVaultHealthRecordingTests()
    {
        _factory = new ScriptedKeyVaultFactory(_vault);
    }

    [Fact]
    public async Task WrapOnCurrentClient_ServiceFailure_RecordsHealthFailureAndRethrowsTheOriginal()
    {
        var provider = CreateProvider();
        var original = new RequestFailedException(ServiceUnavailableStatus, "unavailable");
        _factory.CurrentWrap = (_, _, _, _) => Task.FromException<WrapResult>(original);

        var thrown = await Assert.ThrowsAsync<RequestFailedException>(() => provider.WrapAsync(NewDataKey(), TestContext.Current.CancellationToken));

        Assert.Same(original, thrown);
        Assert.True(_health.IsFailing(_time.GetUtcNow()));
    }

    [Fact]
    public async Task WrapOnCurrentClient_CallersOwnCancellation_RecordsNothing()
    {
        var provider = CreateProvider();
        using var cancellation = new CancellationTokenSource();
        _factory.CurrentWrap = (_, _, _, token) =>
        {
            cancellation.Cancel();
            return Task.FromException<WrapResult>(new OperationCanceledException(token));
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.WrapAsync(NewDataKey(), cancellation.Token));

        Assert.False(_health.IsFailing(_time.GetUtcNow()));
    }

    [Fact]
    public async Task WrapOnCurrentClient_Status400_RecordsNothing()
    {
        var provider = CreateProvider();
        _factory.CurrentWrap = (_, _, _, _) =>
            Task.FromException<WrapResult>(new RequestFailedException(BadRequestStatus, "BadParameter"));

        var exception = await Assert.ThrowsAsync<RequestFailedException>(() => provider.WrapAsync(NewDataKey(), TestContext.Current.CancellationToken));

        Assert.Equal(BadRequestStatus, exception.Status);
        Assert.False(_health.IsFailing(_time.GetUtcNow()));
    }

    public void Dispose() => _vault.Dispose();

    private static byte[] NewDataKey() => RandomNumberGenerator.GetBytes(DataKeyLength);

    private KeyVaultKeyWrapProvider CreateProvider() =>
        new(_factory, Options.Create(new EncryptionOptions
        {
            Provider = KeyWrapProviderKind.KeyVault,
            KeyVaultKeyId = FakeKeyVault.VersionlessKeyId,
            KeyVaultRefreshInterval = RefreshInterval,
        }), _time, _health, new SharpVaultMetrics(new TestMeterFactory()), new CollectingLogger<KeyVaultKeyWrapProvider>());
}
