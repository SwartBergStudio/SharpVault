// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Core;
using Azure.Core.Pipeline;
using SharpVault.Infrastructure.Storage;

namespace SharpVault.IntegrationTests.Storage;

public sealed class StaleEtagTransport : HttpPipelineTransport, IDisposable
{
    private const string IfMatchHeader = "If-Match";
    private const string StaleEtag = "W/\"datetime'2000-01-01T00%3A00%3A00.0000000Z'\"";

    private readonly HttpClientTransport _inner = new();
    private volatile bool _armed;
    private int _updates;

    public int Updates => Volatile.Read(ref _updates);

    public void Arm() => _armed = true;

    public void Dispose() => _inner.Dispose();

    public override Request CreateRequest() => _inner.CreateRequest();

    public override void Process(HttpMessage message) => _inner.Process(message);

    public override async ValueTask ProcessAsync(HttpMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (_armed && message.Request.Method == RequestMethod.Put && message.Request.Uri.ToString().Contains(TableNames.RevealCounters, StringComparison.Ordinal))
        {
            Interlocked.Increment(ref _updates);
            message.Request.Headers.SetValue(IfMatchHeader, StaleEtag);
        }

        await _inner.ProcessAsync(message);
    }
}
