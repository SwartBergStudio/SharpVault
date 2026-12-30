// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Time.Testing;

namespace SharpVault.UnitTests.Web;

internal sealed class ObservedClock(DateTimeOffset start) : FakeTimeProvider(start)
{
    private int _timersCreated;

    public bool TimerCreated => Volatile.Read(ref _timersCreated) > 0;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        Interlocked.Increment(ref _timersCreated);
        return base.CreateTimer(callback, state, dueTime, period);
    }
}
