// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.OneTimeLinks.Common;
using SharpVault.Application.Features.Settings.Common;
using SharpVault.Application.Features.Tenancy;
using SharpVault.Application.Features.Transfers.Common;
using SharpVault.Domain.Settings;
using SharpVault.UnitTests.Support;

namespace SharpVault.UnitTests.Application.Settings;

[Trait("Category", "Security")]
public sealed class CachedSettingsProviderTests
{
    private static readonly TimeSpan HangGuard = TimeSpan.FromSeconds(5);

    private readonly ISettingsStore _store = Substitute.For<ISettingsStore>();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task Provider_FreshValue_NoStoreCall()
    {
        var provider = Create();
        provider.Publish(StubSettingsProvider.DefaultSettings with { AllowGuests = true });

        var settings = await provider.GetAsync(Cancellation());

        Assert.True(settings.AllowGuests);
        await _store.DidNotReceive().GetAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Provider_StoreThrows_ReturnsGuestsAndLinksOff()
    {
        _store.GetAsync(Arg.Any<CancellationToken>()).Returns<Task<Versioned<OrganisationSettings>?>>(_ => throw new InvalidOperationException("boom"));
        var provider = Create(allowGuests: true, linksEnabled: true);

        var settings = await provider.GetAsync(Cancellation());

        Assert.False(settings.AllowGuests);
        Assert.False(settings.OneTimeLinksEnabled);
    }

    [Fact]
    public async Task Provider_FailClosed_RetriesAfterFiveSeconds()
    {
        var calls = 0;
        _store.GetAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            calls++;
            return calls == 1
                ? throw new InvalidOperationException("boom")
                : Task.FromResult<Versioned<OrganisationSettings>?>(new Versioned<OrganisationSettings>(
                    new OrganisationSettings { AllowGuests = true }, "W/\"datetime'2026-06-01T12%3A00%3A00.0000000Z'\""));
        });
        var provider = Create(allowGuests: true);
        Assert.False((await provider.GetAsync(Cancellation())).AllowGuests);

        _time.Advance(TimeSpan.FromSeconds(4));
        Assert.False((await provider.GetAsync(Cancellation())).AllowGuests);
        Assert.Equal(1, calls);

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.True((await provider.GetAsync(Cancellation())).AllowGuests);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task Provider_ConcurrentCallsAfterExpiry_OneStorageRead()
    {
        var provider = Create();
        provider.Publish(StubSettingsProvider.DefaultSettings);
        _time.Advance(SettingsLimits.CacheTtl + TimeSpan.FromSeconds(1));
        var read = new TaskCompletionSource<Versioned<OrganisationSettings>?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _store.GetAsync(Arg.Any<CancellationToken>()).Returns(read.Task);

        var callers = Enumerable.Range(0, 10).Select(_ => provider.GetAsync(Cancellation()).AsTask()).ToArray();
        read.SetResult(null);
        var results = await Task.WhenAll(callers).WaitAsync(HangGuard, TestContext.Current.CancellationToken);

        Assert.All(results, settings => Assert.False(settings.AllowGuests));
        await _store.Received(1).GetAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Provider_ReadStartedBeforePublish_KeepsPublishedValue()
    {
        var read = new TaskCompletionSource<Versioned<OrganisationSettings>?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _store.GetAsync(Arg.Any<CancellationToken>()).Returns(read.Task);
        var provider = Create();
        var pending = provider.GetAsync(Cancellation()).AsTask();

        provider.Publish(StubSettingsProvider.DefaultSettings with { AllowGuests = false });
        read.SetResult(new Versioned<OrganisationSettings>(new OrganisationSettings { AllowGuests = true }, "W/\"datetime'2026-06-01T12%3A00%3A00.0000000Z'\""));
        await pending.WaitAsync(HangGuard, TestContext.Current.CancellationToken);

        var settings = await provider.GetAsync(Cancellation());

        Assert.False(settings.AllowGuests);
        await _store.Received(1).GetAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Provider_OtherInstance_SeesChangeOnlyAfterTtl()
    {
        var stored = (Versioned<OrganisationSettings>?)null;
        _store.GetAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(stored));
        var reader = Create();
        var writer = Create();
        Assert.False((await reader.GetAsync(Cancellation())).AllowGuests);

        stored = new Versioned<OrganisationSettings>(new OrganisationSettings { AllowGuests = true }, "W/\"datetime'2026-06-01T12%3A00%3A01.0000000Z'\"");
        writer.Publish(StubSettingsProvider.DefaultSettings with { AllowGuests = true });
        Assert.True((await writer.GetAsync(Cancellation())).AllowGuests);
        Assert.False((await reader.GetAsync(Cancellation())).AllowGuests);

        _time.Advance(SettingsLimits.CacheTtl - TimeSpan.FromSeconds(1));
        Assert.False((await reader.GetAsync(Cancellation())).AllowGuests);

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.True((await reader.GetAsync(Cancellation())).AllowGuests);
    }

    private static CancellationToken Cancellation() => TestContext.Current.CancellationToken;

    private CachedSettingsProvider Create(bool allowGuests = false, bool linksEnabled = false) =>
        new(
            _store,
            MonitorOf(new TenancyOptions { AllowGuests = allowGuests }),
            MonitorOf(new OneTimeLinkOptions { Enabled = linksEnabled }),
            MonitorOf(new TransferOptions()),
            MonitorOf(new SessionTimeoutOptions()),
            _time,
            NullLogger<CachedSettingsProvider>.Instance);

    private static IOptionsMonitor<T> MonitorOf<T>(T value)
    {
        var monitor = Substitute.For<IOptionsMonitor<T>>();
        monitor.CurrentValue.Returns(value);
        return monitor;
    }
}
