// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Diagnostics.Metrics;

namespace SharpVault.IntegrationTests.Support.Diagnostics;

internal sealed record MetricMeasurement(string Instrument, long Value, IReadOnlyDictionary<string, object?> Tags);

internal sealed class MetricCapture : IDisposable
{
    private readonly MeterListener _listener = new();
    private readonly ConcurrentQueue<MetricMeasurement> _measurements = new();

    public MetricCapture(CapturingMeterFactory meters)
    {
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (meters.Owns(instrument.Meter))
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
            _measurements.Enqueue(new MetricMeasurement(instrument.Name, value, ToDictionary(tags))));
        _listener.Start();
    }

    public IReadOnlyList<MetricMeasurement> Measurements => [.. _measurements];

    public static KeyValuePair<string, object?> Tag(string key, object? value) => new(key, value);

    public long Sum(string instrument, params KeyValuePair<string, object?>[] tags) =>
        Measurements
            .Where(measurement => measurement.Instrument == instrument && tags.All(tag => measurement.Tags.TryGetValue(tag.Key, out var value) && Equals(value, tag.Value)))
            .Sum(measurement => measurement.Value);

    public void Dispose() => _listener.Dispose();

    private static Dictionary<string, object?> ToDictionary(ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        var result = new Dictionary<string, object?>(tags.Length, StringComparer.Ordinal);
        foreach (var tag in tags)
        {
            result[tag.Key] = tag.Value;
        }

        return result;
    }
}
