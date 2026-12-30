// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Claims;

namespace SharpVault.Web.Security;

public sealed partial class PendingSharedRevocations(TimeProvider timeProvider, ILogger<PendingSharedRevocations> logger)
{
    public const int Capacity = 1000;

    public const int MaxAttempts = 10;

    public static readonly TimeSpan RetryPeriod = TimeSpan.FromSeconds(30);

    private readonly Dictionary<string, PendingSharedRevocation> _entries = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    public async Task<SharedRevokeOutcome> RevokeOrQueueAsync(
        ISharedSessionClient shared,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var held = new HeldAccessToken();
        var outcome = await shared.RevokeAsync(principal, held, cancellationToken);
        if (outcome == SharedRevokeOutcome.Failed)
        {
            TryEnqueue(principal, held);
        }

        return outcome;
    }

    public bool TryEnqueue(ClaimsPrincipal principal, HeldAccessToken held)
    {
        if (!SessionRevalidator.TryReadSession(principal, out var sessionId, out var expiresAt))
        {
            return false;
        }

        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            if (_entries.ContainsKey(sessionId))
            {
                return true;
            }

            if (_entries.Count < Capacity)
            {
                _entries[sessionId] = new PendingSharedRevocation(principal, held, expiresAt, now);
                return true;
            }
        }

        LogQueueFull(logger, Capacity);
        return false;
    }

    public List<(string SessionId, ClaimsPrincipal Principal, HeldAccessToken Held, DateTimeOffset ExpiresAt)> TakeDue(DateTimeOffset now)
    {
        lock (_gate)
        {
            RemoveExpired(now);
            var due = new List<(string, ClaimsPrincipal, HeldAccessToken, DateTimeOffset)>();
            foreach (var (sessionId, entry) in _entries)
            {
                if (entry.NextAttemptAt <= now)
                {
                    entry.Attempts++;
                    entry.NextAttemptAt = now + RetryPeriod;
                    due.Add((sessionId, entry.Principal, entry.Held, entry.ExpiresAt));
                }
            }

            return due;
        }
    }

    public bool Complete(string sessionId, SharedRevokeOutcome outcome)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(sessionId, out var entry))
            {
                return false;
            }

            if (outcome == SharedRevokeOutcome.Failed && entry.Attempts < MaxAttempts)
            {
                return false;
            }

            _entries.Remove(sessionId);
            return true;
        }
    }

    public void Remove(string sessionId)
    {
        lock (_gate)
        {
            _entries.Remove(sessionId);
        }
    }

    private void RemoveExpired(DateTimeOffset now)
    {
        foreach (var sessionId in _entries.Where(entry => entry.Value.ExpiresAt <= now).Select(entry => entry.Key).ToList())
        {
            _entries.Remove(sessionId);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The shared session revoke queue is full at {Capacity} entries, so a revoke was dropped")]
    private static partial void LogQueueFull(ILogger logger, int capacity);
}
