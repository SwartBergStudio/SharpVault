// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Threading.RateLimiting;

namespace SharpVault.Api.RateLimiting;

/// <summary>
/// Lets one user's requests on this instance update the shared reveal counter one at a time, so that a burst
/// from one user does not conflict with itself.
/// </summary>
public sealed class RevealTurns : IDisposable
{
    public const int MaxWaiting = 1000;

    private readonly PartitionedRateLimiter<Guid> _limiter = PartitionedRateLimiter.Create<Guid, Guid>(
        userId => RateLimitPartition.GetConcurrencyLimiter(userId, _ => new ConcurrencyLimiterOptions
        {
            PermitLimit = 1,
            QueueLimit = MaxWaiting,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
        }));

    public ValueTask<RateLimitLease> WaitAsync(Guid userId, CancellationToken cancellationToken) =>
        _limiter.AcquireAsync(userId, permitCount: 1, cancellationToken);

    public void Dispose() => _limiter.Dispose();
}
