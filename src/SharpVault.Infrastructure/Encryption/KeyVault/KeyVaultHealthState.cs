// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Infrastructure.Encryption.KeyVault;

public sealed class KeyVaultHealthState
{
    public static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(5);

    private const long NoOutcome = 0;
    private const long FailureBit = 1;
    private const int TicksShift = 1;

    private long _latestOutcome = NoOutcome;

    public void RecordSuccess(DateTimeOffset now) => Interlocked.Exchange(ref _latestOutcome, Encode(now, isFailure: false));

    public void RecordFailure(DateTimeOffset now) => Interlocked.Exchange(ref _latestOutcome, Encode(now, isFailure: true));

    public bool IsFailing(DateTimeOffset now)
    {
        var outcome = Interlocked.Read(ref _latestOutcome);
        if (outcome == NoOutcome || (outcome & FailureBit) == 0)
        {
            return false;
        }

        var failedAtTicks = outcome >> TicksShift;
        return now.UtcTicks - failedAtTicks <= FailureWindow.Ticks;
    }

    private static long Encode(DateTimeOffset at, bool isFailure) =>
        (at.UtcTicks << TicksShift) | (isFailure ? FailureBit : NoOutcome);
}
