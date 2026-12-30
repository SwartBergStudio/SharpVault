// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.OneTimeLinks.Common;
using SharpVault.Application.Features.Settings.Common;
using SharpVault.Application.Features.Tenancy;
using SharpVault.Application.Features.Transfers.Common;
using SharpVault.Domain.Settings;

namespace SharpVault.Benchmarks.Settings;

[MemoryDiagnoser]
public class SettingsProviderBenchmarks
{
    private CachedSettingsProvider _provider = null!;

    [GlobalSetup]
    public void Setup()
    {
        _provider = new CachedSettingsProvider(
            new EmptySettingsStore(),
            new FixedOptions<TenancyOptions>(new TenancyOptions()),
            new FixedOptions<OneTimeLinkOptions>(new OneTimeLinkOptions()),
            new FixedOptions<TransferOptions>(new TransferOptions()),
            new FixedOptions<SessionTimeoutOptions>(new SessionTimeoutOptions()),
            new FrozenTimeProvider(new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero)),
            NullLogger<CachedSettingsProvider>.Instance);
        _provider.Publish(SettingsDefaults.From(new TenancyOptions(), new OneTimeLinkOptions(), new TransferOptions(), new SessionTimeoutOptions()));
    }

    [Benchmark]
    public async ValueTask<EffectiveSettings> GetCached() => await _provider.GetAsync(CancellationToken.None);

    private sealed class EmptySettingsStore : ISettingsStore
    {
        public Task<Versioned<OrganisationSettings>?> GetAsync(CancellationToken cancellationToken) => Task.FromResult<Versioned<OrganisationSettings>?>(null);

        public Task<(StoreWriteResult Result, string? ETag)> AddAsync(OrganisationSettings settings, CancellationToken cancellationToken) =>
            Task.FromResult((StoreWriteResult.Written, (string?)null));

        public Task<(StoreWriteResult Result, string? ETag)> ReplaceAsync(OrganisationSettings settings, string etag, CancellationToken cancellationToken) =>
            Task.FromResult((StoreWriteResult.Written, (string?)null));
    }

    private sealed class FixedOptions<T>(T value) : IOptionsMonitor<T>
    {
        public T CurrentValue => value;

        public T Get(string? name) => value;

        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }

    private sealed class FrozenTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
