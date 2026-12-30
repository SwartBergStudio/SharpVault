// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Data.Tables;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Infrastructure.RateLimiting;

namespace SharpVault.IntegrationTests.Support;

public sealed class GatedRevealQuotaStore : IRevealQuotaStore
{
    private readonly TableRevealQuotaStore _inner;
    private readonly Guid _gatedUser;
    private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _gatedCalls;

    public GatedRevealQuotaStore(TableServiceClient tableServiceClient, Guid gatedUser)
    {
        _inner = new TableRevealQuotaStore(tableServiceClient);
        _gatedUser = gatedUser;
    }

    public Task Entered => _entered.Task;

    public int GatedCalls => Volatile.Read(ref _gatedCalls);

    public void Release() => _released.TrySetResult();

    public async Task<RevealQuotaDecision> TryConsumeAsync(Guid userId, DateTimeOffset now, int limit, CancellationToken cancellationToken)
    {
        if (userId == _gatedUser)
        {
            Interlocked.Increment(ref _gatedCalls);
            _entered.TrySetResult();
            await _released.Task.WaitAsync(cancellationToken);
        }

        return await _inner.TryConsumeAsync(userId, now, limit, cancellationToken);
    }

    public Task<int> PurgeExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        _inner.PurgeExpiredAsync(now, cancellationToken);
}
