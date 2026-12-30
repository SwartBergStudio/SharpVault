// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.AspNetCore.Mvc.Testing;

namespace SharpVault.IntegrationTests;

public static class StartupFailureExtensions
{
    private const int MaxAttempts = 5;
    private const string DisposedHostObjectName = nameof(IServiceProvider);

    /// <summary>
    /// Starts a host that is expected to refuse to start. The test host can lose the race with a host that
    /// has already failed and been disposed, and then reports an <see cref="ObjectDisposedException"/> instead
    /// of the reason for the refusal. Only that case is tried again.
    /// </summary>
    public static HttpClient StartExpectingRefusal<TEntryPoint>(this WebApplicationFactory<TEntryPoint> factory)
        where TEntryPoint : class
    {
        ArgumentNullException.ThrowIfNull(factory);

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return factory.CreateClient();
            }
            catch (ObjectDisposedException exception) when (exception.ObjectName == DisposedHostObjectName && attempt < MaxAttempts)
            {
            }
        }
    }
}
