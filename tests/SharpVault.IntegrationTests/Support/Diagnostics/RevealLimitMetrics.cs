// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Diagnostics.Metrics;
using SharpVault.Application.Common.Diagnostics;

namespace SharpVault.IntegrationTests.Support.Diagnostics;

public sealed class RevealLimitMetrics : IDisposable
{
    private const string RejectionsInstrument = "sharpvault.reveal_limit.rejections";
    private const string StoreFailuresInstrument = "sharpvault.reveal_limit.store_failures";

    private readonly MeterListener _listener = new();
    private long _rejections;
    private long _storeFailures;

    public RevealLimitMetrics()
    {
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == SharpVaultMetrics.MeterName && IsTracked(instrument.Name))
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<long>((instrument, value, _, _) =>
        {
            if (instrument.Name == RejectionsInstrument)
            {
                Interlocked.Add(ref _rejections, value);
            }
            else if (instrument.Name == StoreFailuresInstrument)
            {
                Interlocked.Add(ref _storeFailures, value);
            }
        });
        _listener.Start();
    }

    public long Rejections => Interlocked.Read(ref _rejections);

    public long StoreFailures => Interlocked.Read(ref _storeFailures);

    public void Dispose() => _listener.Dispose();

    private static bool IsTracked(string name) => name is RejectionsInstrument or StoreFailuresInstrument;
}
