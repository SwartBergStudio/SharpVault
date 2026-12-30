// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace SharpVault.IntegrationTests.Support;

public sealed class ApiHealthProbe(Func<CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
{
    private readonly ConcurrentQueue<ApiHealthProbeRequest> _requests = new();

    public static ApiHealthProbe Answering() => new(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
    {
        Content = new StringContent("Healthy", Encoding.UTF8, "text/plain"),
    }));

    public static ApiHealthProbe Unreachable(string exceptionMessage) =>
        new(_ => Task.FromException<HttpResponseMessage>(new HttpRequestException(exceptionMessage)));

    public int Calls => _requests.Count;

    public IReadOnlyList<ApiHealthProbeRequest> Requests => [.. _requests];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        _requests.Enqueue(new ApiHealthProbeRequest(
            request.RequestUri?.AbsolutePath ?? string.Empty,
            request.Headers.Authorization?.ToString()));
        return answer(cancellationToken);
    }
}

public sealed record ApiHealthProbeRequest(string Path, string? Authorization);
