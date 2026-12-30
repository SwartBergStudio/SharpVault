// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Features.OneTimeLinks.Common;
using SharpVault.Application.Features.Settings.Common;
using SharpVault.Application.Features.Tenancy;
using SharpVault.Application.Features.Transfers.Common;

namespace SharpVault.UnitTests.Application.Settings;

public sealed class CachedSettingsProviderDefaultsTests
{
    private static readonly TimeSpan HangGuard = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task GetAsync_ConfigurationInvalidDuringRead_FailsTheCallThenRecovers()
    {
        var tenancy = Substitute.For<IOptionsMonitor<TenancyOptions>>();
        var isInvalid = true;
        tenancy.CurrentValue.Returns(_ => isInvalid
            ? throw new OptionsValidationException(nameof(TenancyOptions), typeof(TenancyOptions), ["invalid"])
            : new TenancyOptions());
        var provider = new CachedSettingsProvider(
            Substitute.For<ISettingsStore>(),
            tenancy,
            MonitorOf(new OneTimeLinkOptions()),
            MonitorOf(new TransferOptions()),
            MonitorOf(new SessionTimeoutOptions()),
            TimeProvider.System,
            NullLogger<CachedSettingsProvider>.Instance);
        var cancellationToken = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<OptionsValidationException>(
            () => provider.GetAsync(cancellationToken).AsTask().WaitAsync(HangGuard, cancellationToken));

        isInvalid = false;
        var settings = await provider.GetAsync(cancellationToken).AsTask().WaitAsync(HangGuard, cancellationToken);

        Assert.False(settings.AllowGuests);
    }

    private static IOptionsMonitor<T> MonitorOf<T>(T value)
    {
        var monitor = Substitute.For<IOptionsMonitor<T>>();
        monitor.CurrentValue.Returns(value);
        return monitor;
    }
}
