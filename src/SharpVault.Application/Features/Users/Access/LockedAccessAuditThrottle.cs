// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace SharpVault.Application.Features.Users.Access;

public sealed class LockedAccessAuditThrottle(IOptions<UserAccessOptions> options, TimeProvider timeProvider) : IDisposable
{
    private readonly object _gate = new();
    private readonly MemoryCache _claims = new(new MemoryCacheOptions { SizeLimit = options.Value.CacheMaxEntries });
    private readonly TimeSpan _interval = options.Value.DeniedAuditInterval;

    public bool TryClaim(Guid userId)
    {
        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            if (_claims.TryGetValue(userId, out DateTimeOffset claimedUntil) && now < claimedUntil)
            {
                return false;
            }

            _claims.Set(
                userId,
                now + _interval,
                new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = _interval });
            return true;
        }
    }

    public void Dispose() => _claims.Dispose();
}
