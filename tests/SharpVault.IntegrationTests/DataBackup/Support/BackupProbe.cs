// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using Azure.Core;
using Azure.Core.Pipeline;

namespace SharpVault.IntegrationTests.DataBackup.Support;

public sealed class BackupProbe : HttpPipelinePolicy
{
    private readonly ConcurrentQueue<BackupRequest> _requests = new();
    private Func<BackupRequest, Task>? _onRequest;

    public IReadOnlyList<BackupRequest> Requests => [.. _requests];

    public void OnRequest(Func<BackupRequest, Task> onRequest) => _onRequest = onRequest;

    public override void Process(HttpMessage message, ReadOnlyMemory<HttpPipelinePolicy> pipeline)
    {
        _requests.Enqueue(BackupRequest.From(message));
        ProcessNext(message, pipeline);
    }

    public override async ValueTask ProcessAsync(HttpMessage message, ReadOnlyMemory<HttpPipelinePolicy> pipeline)
    {
        var request = BackupRequest.From(message);
        _requests.Enqueue(request);
        if (_onRequest is { } onRequest)
        {
            await onRequest(request);
        }

        await ProcessNextAsync(message, pipeline);
    }
}
