// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.Users.Common;
using SharpVault.Application.Features.Vault.Common;
using SharpVault.Domain.Audit;
using SharpVault.Domain.Users;

namespace SharpVault.Application.Features.Users.Access;

public sealed partial class UserAccessGate(
    IUserStore users,
    IAuditLog auditLog,
    IUserAccessCache cache,
    LockedAccessAuditThrottle deniedAudits,
    TimeProvider timeProvider,
    IOptions<UserAccessOptions> options,
    ILogger<UserAccessGate> logger) : IUserAccessGate
{
    public async Task<UserAccessDecision> CheckAsync(SignedInUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);

        var now = timeProvider.GetUtcNow();
        if (cache.TryGet(user.UserId, out var cached))
        {
            if (UserLockRules.IsLockedAt(cached.Status, cached.ScheduledLockAt, now))
            {
                return await DenyLockedAsync(user);
            }

            if (!IsSignInDue(cached.LastSignInAt, now)
                && !RoleObservation.IsNewer(cached.IsAdmin, cached.RoleObservedAt, user.IsAdmin, user.TokenIssuedAt))
            {
                return UserAccessDecision.Allowed;
            }
        }

        var stored = await users.GetAsync(user.UserId, cancellationToken);
        if (stored is null)
        {
            return await ProvisionAsync(user, now, cancellationToken);
        }

        if (UserLockRules.IsLockedAt(stored.Value.Status, stored.Value.ScheduledLockAt, now))
        {
            CacheState(stored.Value);
            LogLockedUserDenied(logger, user.UserId);
            return await DenyLockedAsync(user);
        }

        if (IsSignInDue(stored.Value.LastSignInAt, now))
        {
            return await RecordSignInAsync(user, stored, now, cancellationToken);
        }

        if (RoleObservation.IsNewer(stored.Value.IsAdmin, stored.Value.RoleObservedAt, user.IsAdmin, user.TokenIssuedAt))
        {
            return await RecordRoleAsync(user, stored, cancellationToken);
        }

        CacheState(stored.Value);
        return UserAccessDecision.Allowed;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "User {UserId} provisioned")]
    private static partial void LogUserProvisioned(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Sign-in recorded for user {UserId}")]
    private static partial void LogSignInRecorded(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Role observation recorded for user {UserId}: admin {IsAdmin}")]
    private static partial void LogRoleRecorded(ILogger logger, Guid userId, bool isAdmin);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Access denied for locked user {UserId}")]
    private static partial void LogLockedUserDenied(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Sign-in write for user {UserId} lost to a concurrent change")]
    private static partial void LogSignInWriteConflict(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Sign-in audit entry for user {UserId} could not be written")]
    private static partial void LogSignInAuditFailed(ILogger logger, Guid userId, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Denied-access audit entry for user {UserId} could not be written ({ExceptionType})")]
    private static partial void LogDeniedAuditFailed(ILogger logger, Guid userId, string exceptionType);

    private bool IsSignInDue(DateTimeOffset lastSignInAt, DateTimeOffset now) =>
        now - lastSignInAt >= options.Value.SignInRecordInterval;

    private void CacheState(User user) =>
        cache.Set(user.Id, new CachedUserAccess(user.Status, user.LastSignInAt, user.IsAdmin, user.RoleObservedAt, user.ScheduledLockAt));

    private static (bool IsAdmin, DateTimeOffset? ObservedAt) ObserveRole(bool storedIsAdmin, DateTimeOffset? storedAt, SignedInUser user) =>
        RoleObservation.IsNewer(storedIsAdmin, storedAt, user.IsAdmin, user.TokenIssuedAt)
            ? (user.IsAdmin, user.TokenIssuedAt)
            : (storedIsAdmin, storedAt);

    private async Task<UserAccessDecision> ProvisionAsync(SignedInUser user, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var (isAdmin, observedAt) = ObserveRole(false, null, user);
        var newUser = new User
        {
            Id = user.UserId,
            DisplayName = UserProfileText.NormalizeDisplayName(user.DisplayName),
            Email = UserProfileText.NormalizeEmail(user.Email),
            Status = UserStatus.Active,
            CreatedAt = now,
            LastSignInAt = now,
            IsAdmin = isAdmin,
            RoleObservedAt = observedAt,
        };

        cancellationToken.ThrowIfCancellationRequested();
        using var recording = new CancellationTokenSource(VaultLimits.CommittedAuditTimeout, timeProvider);
        var result = await users.AddAsync(newUser, recording.Token);
        if (result != StoreWriteResult.Written)
        {
            return await ReloadAsync(user, recording.Token);
        }

        await AppendSignInAsync(user, now, recording.Token);
        CacheState(newUser);
        LogUserProvisioned(logger, user.UserId);
        return UserAccessDecision.Allowed;
    }

    private async Task<UserAccessDecision> RecordSignInAsync(
        SignedInUser user,
        Versioned<User> stored,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var (isAdmin, observedAt) = ObserveRole(stored.Value.IsAdmin, stored.Value.RoleObservedAt, user);
        var updated = new User
        {
            Id = stored.Value.Id,
            DisplayName = UserProfileText.NormalizeDisplayName(user.DisplayName),
            Email = UserProfileText.NormalizeEmail(user.Email),
            Status = stored.Value.Status,
            CreatedAt = stored.Value.CreatedAt,
            LastSignInAt = now,
            IsAdmin = isAdmin,
            RoleObservedAt = observedAt,
            ScheduledLockId = stored.Value.ScheduledLockId,
            ScheduledLockAt = stored.Value.ScheduledLockAt,
        };

        cancellationToken.ThrowIfCancellationRequested();
        using var recording = new CancellationTokenSource(VaultLimits.CommittedAuditTimeout, timeProvider);
        var result = await users.ReplaceAsync(updated, stored.ETag, recording.Token);
        if (result != StoreWriteResult.Written)
        {
            LogSignInWriteConflict(logger, user.UserId);
            return await ReloadAsync(user, recording.Token);
        }

        await AppendSignInAsync(user, now, recording.Token);
        CacheState(updated);
        LogSignInRecorded(logger, user.UserId);
        return UserAccessDecision.Allowed;
    }

    private async Task<UserAccessDecision> RecordRoleAsync(
        SignedInUser user,
        Versioned<User> stored,
        CancellationToken cancellationToken)
    {
        var updated = new User
        {
            Id = stored.Value.Id,
            DisplayName = stored.Value.DisplayName,
            Email = stored.Value.Email,
            Status = stored.Value.Status,
            CreatedAt = stored.Value.CreatedAt,
            LastSignInAt = stored.Value.LastSignInAt,
            IsAdmin = user.IsAdmin,
            RoleObservedAt = user.TokenIssuedAt,
            ScheduledLockId = stored.Value.ScheduledLockId,
            ScheduledLockAt = stored.Value.ScheduledLockAt,
        };

        var result = await users.ReplaceAsync(updated, stored.ETag, cancellationToken);
        if (result != StoreWriteResult.Written)
        {
            LogSignInWriteConflict(logger, user.UserId);
            return await ReloadAsync(user, cancellationToken);
        }

        CacheState(updated);
        LogRoleRecorded(logger, user.UserId, user.IsAdmin);
        return UserAccessDecision.Allowed;
    }

    private async Task<UserAccessDecision> ReloadAsync(SignedInUser user, CancellationToken cancellationToken)
    {
        var reloaded = await users.GetAsync(user.UserId, cancellationToken)
            ?? throw new InvalidOperationException(UserAccessMessages.UserRowMissing);

        CacheState(reloaded.Value);
        if (UserLockRules.IsLockedAt(reloaded.Value.Status, reloaded.Value.ScheduledLockAt, timeProvider.GetUtcNow()))
        {
            return await DenyLockedAsync(user);
        }

        return UserAccessDecision.Allowed;
    }

    private async Task<UserAccessDecision> DenyLockedAsync(SignedInUser user)
    {
        if (deniedAudits.TryClaim(user.UserId))
        {
            await AppendLockedDeniedAsync(user);
        }

        return UserAccessDecision.Denied;
    }

    private async Task AppendLockedDeniedAsync(SignedInUser user)
    {
        var entry = new AuditEntry
        {
            Id = Guid.NewGuid(),
            EventType = AuditEventType.LockedUserDenied,
            ActorId = user.UserId,
            TargetId = null,
            OccurredAt = timeProvider.GetUtcNow(),
            IpAddress = UserProfileText.NormalizeIpAddress(user.IpAddress),
            Reason = null,
        };

        using var timeout = new CancellationTokenSource(VaultLimits.CommittedAuditTimeout, timeProvider);
        try
        {
            await auditLog.AppendAsync(entry, timeout.Token);
        }
        catch (Exception exception)
        {
            LogDeniedAuditFailed(logger, user.UserId, exception.GetType().Name);
        }
    }

    private async Task AppendSignInAsync(SignedInUser user, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var entry = new AuditEntry
        {
            Id = Guid.NewGuid(),
            EventType = AuditEventType.SignIn,
            ActorId = user.UserId,
            TargetId = null,
            OccurredAt = now,
            IpAddress = UserProfileText.NormalizeIpAddress(user.IpAddress),
            Reason = null,
        };

        try
        {
            await auditLog.AppendAsync(entry, cancellationToken);
        }
        catch (Exception exception)
        {
            LogSignInAuditFailed(logger, user.UserId, exception);
            throw;
        }
    }
}
