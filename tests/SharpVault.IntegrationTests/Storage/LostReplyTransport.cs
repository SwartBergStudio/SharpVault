// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Core;
using Azure.Core.Pipeline;

namespace SharpVault.IntegrationTests.Storage;

public sealed class LostReplyTransport : HttpPipelineTransport, IDisposable
{
    private readonly HttpClientTransport _inner = new();
    private Fault? _fault;
    private int _requests;

    public bool Fired { get; private set; }

    public int Requests => _requests;

    public void LoseNextReply(RequestMethod method, bool commit = true, Func<Task>? beforeResend = null, Func<bool>? when = null)
    {
        Fired = false;
        _requests = 0;
        _fault = new Fault(method, commit, beforeResend, when);
    }

    public void ClearRequests() => _requests = 0;

    public void Dispose() => _inner.Dispose();

    public override Request CreateRequest() => _inner.CreateRequest();

    public override void Process(HttpMessage message) => _inner.Process(message);

    public override async ValueTask ProcessAsync(HttpMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        Interlocked.Increment(ref _requests);
        var fault = _fault;
        if (fault is null || message.Request.Method != fault.Method || fault.When?.Invoke() == false || Interlocked.CompareExchange(ref _fault, null, fault) != fault)
        {
            await _inner.ProcessAsync(message);
            return;
        }

        Fired = true;
        if (fault.Commit)
        {
            await _inner.ProcessAsync(message);
            Assert.InRange(message.Response.Status, 200, 299);
        }

        if (fault.BeforeResend is { } beforeResend)
        {
            await beforeResend();
        }

        throw new IOException("The connection closed before the reply arrived.");
    }

    private sealed record Fault(RequestMethod Method, bool Commit, Func<Task>? BeforeResend, Func<bool>? When);
}
