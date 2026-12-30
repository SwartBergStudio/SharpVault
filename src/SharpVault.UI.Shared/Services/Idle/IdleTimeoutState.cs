// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Options;

namespace SharpVault.UI.Shared.Services.Idle;

public sealed class IdleTimeoutState
{
    private TimeSpan _timeout;

    public IdleTimeoutState(IOptions<IdleLockOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _timeout = options.Value.Timeout;
    }

    public TimeSpan Timeout => _timeout;

    public event Func<Task>? Changed;

    public async Task ApplyAsync(TimeSpan timeout)
    {
        if (timeout < IdleLockOptions.MinimumTimeout || timeout > IdleLockOptions.MaximumTimeout || timeout == _timeout)
        {
            return;
        }

        _timeout = timeout;
        var handlers = Changed;
        if (handlers is null)
        {
            return;
        }

        foreach (var handler in handlers.GetInvocationList().Cast<Func<Task>>())
        {
            await handler();
        }
    }
}
