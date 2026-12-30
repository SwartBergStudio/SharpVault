// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Threading;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Features.OneTimeLinks.Common;
using SharpVault.Application.Features.Tenancy;
using SharpVault.Application.Features.Transfers.Common;

namespace SharpVault.Application.Features.Settings.Common;

public sealed partial class CachedSettingsProvider(
    ISettingsStore store,
    IOptionsMonitor<TenancyOptions> tenancy,
    IOptionsMonitor<OneTimeLinkOptions> oneTimeLinks,
    IOptionsMonitor<TransferOptions> transfers,
    IOptionsMonitor<SessionTimeoutOptions> sessionTimeouts,
    TimeProvider timeProvider,
    ILogger<CachedSettingsProvider> logger) : ISettingsProvider
{
    private readonly Lock _gate = new();

    private EffectiveSettings? _cached;

    private DateTimeOffset _expiresAt;

    private Task<EffectiveSettings>? _inFlight;

    private long _generation;

    public ValueTask<EffectiveSettings> GetAsync(CancellationToken cancellationToken)
    {
        Task<EffectiveSettings> shared;
        TaskCompletionSource<EffectiveSettings>? started = null;
        long generation;

        lock (_gate)
        {
            var cached = _cached;
            if (cached is not null && timeProvider.GetUtcNow() < _expiresAt)
            {
                return ValueTask.FromResult(cached);
            }

            if (_inFlight is null)
            {
                started = new TaskCompletionSource<EffectiveSettings>(TaskCreationOptions.RunContinuationsAsynchronously);
                _inFlight = started.Task;
            }

            shared = _inFlight;
            generation = _generation;
        }

        if (started is not null)
        {
            _ = CompleteReadAsync(started, generation);
        }

        return new ValueTask<EffectiveSettings>(shared.WaitAsync(cancellationToken));
    }

    public void Publish(EffectiveSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        lock (_gate)
        {
            _generation++;
            _inFlight = null;
            _cached = settings;
            _expiresAt = timeProvider.GetUtcNow() + SettingsLimits.CacheTtl;
        }
    }

    public void Invalidate()
    {
        lock (_gate)
        {
            _generation++;
            _inFlight = null;
            _cached = null;
        }
    }

    private async Task CompleteReadAsync(TaskCompletionSource<EffectiveSettings> completion, long generation)
    {
        try
        {
            var (settings, ttl) = await ReadAsync().ConfigureAwait(false);

            lock (_gate)
            {
                if (generation == _generation)
                {
                    _inFlight = null;
                    _cached = settings;
                    _expiresAt = timeProvider.GetUtcNow() + ttl;
                }
            }

            completion.SetResult(settings);
        }
        catch (Exception exception)
        {
            lock (_gate)
            {
                if (generation == _generation)
                {
                    _inFlight = null;
                }
            }

            completion.SetException(exception);
        }
    }

    private async Task<(EffectiveSettings Settings, TimeSpan Ttl)> ReadAsync()
    {
        try
        {
            using var timeout = new CancellationTokenSource(SettingsLimits.ReadTimeout);
            var stored = await store.GetAsync(timeout.Token).ConfigureAwait(false);
            return (SettingsResolver.Resolve(stored?.Value, Defaults, logger), SettingsLimits.CacheTtl);
        }
        catch (Exception exception)
        {
            LogSettingsReadFailed(logger, exception.GetType().Name);
            return (SettingsDefaults.FailClosed(Defaults), SettingsLimits.FailureCacheTtl);
        }
    }

    private EffectiveSettings Defaults =>
        SettingsDefaults.From(tenancy.CurrentValue, oneTimeLinks.CurrentValue, transfers.CurrentValue, sessionTimeouts.CurrentValue);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Organisation settings could not be read ({ExceptionType}), so guest access and one-time links stay off until the next read")]
    private static partial void LogSettingsReadFailed(ILogger logger, string exceptionType);
}
