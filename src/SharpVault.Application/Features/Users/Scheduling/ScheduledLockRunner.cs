// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.Users.Common;
using SharpVault.Domain.Audit;
using SharpVault.Domain.Maintenance;
using SharpVault.Domain.Users;

namespace SharpVault.Application.Features.Users.Scheduling;

public sealed partial class ScheduledLockRunner(
    ILockScheduleStore schedules,
    IUserStore users,
    IUserAccessCache cache,
    AdminAuditWriter audit,
    LockConsequences consequences,
    IMaintenanceLeaseStore leases,
    TimeProvider timeProvider,
    IOptions<ScheduledLockOptions> options,
    ILogger<ScheduledLockRunner> logger) : IScheduledLockRunner
{
    public const string LeaseName = "scheduled-locks";

    private const int MaxAttempts = 3;
    private const int MaxAdminsChecked = 100;

    private readonly string _holderId = Guid.NewGuid().ToString("D");

    public async Task<ScheduledLockRunResult> RunOnceAsync(CancellationToken cancellationToken)
    {
        var due = await schedules.ListDueAsync(timeProvider.GetUtcNow(), LockScheduleLimits.MaxDuePerRun, cancellationToken);
        if (due.Count == 0)
        {
            return ScheduledLockRunResult.Idle;
        }

        var settings = options.Value;
        var acquired = await leases.TryAcquireAsync(LeaseName, _holderId, settings.LeaseDuration, cancellationToken);
        if (acquired is null)
        {
            LogSkipped(logger);
            return ScheduledLockRunResult.NotAcquired;
        }

        var tally = new Tally();
        var current = acquired;
        var lost = false;
        try
        {
            foreach (var schedule in due)
            {
                var renewed = await leases.RenewAsync(current.Value, current.ETag, settings.LeaseDuration, cancellationToken);
                if (renewed is null)
                {
                    lost = true;
                    LogLeaseLost(logger);
                    break;
                }

                current = renewed;
                await RunEntryAsync(schedule, tally, cancellationToken);
            }
        }
        finally
        {
            if (!lost)
            {
                await ReleaseLeaseAsync(current, cancellationToken);
            }
        }

        var result = tally.ToResult(lost);
        LogFinished(logger, result.Applied, result.Refused, result.Removed, result.Deferred, result.Failed);
        return result;
    }

    private async Task RunEntryAsync(LockSchedule schedule, Tally tally, CancellationToken cancellationToken)
    {
        try
        {
            tally.Record(await ApplyEntryAsync(schedule, cancellationToken));
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            tally.Failed++;
            LogEntryFailed(logger, schedule.Id, exception.GetType().Name);
        }
    }

    private async Task<EntryOutcome> ApplyEntryAsync(LockSchedule schedule, CancellationToken cancellationToken)
    {
        var stored = await users.GetAsync(schedule.UserId, cancellationToken);
        if (stored is null || stored.Value.ScheduledLockId != schedule.Id)
        {
            await schedules.DeleteAsync(schedule, cancellationToken);
            return EntryOutcome.Removed;
        }

        if (stored.Value.Status == UserStatus.Locked)
        {
            return await FinishAsync(schedule, cancellationToken);
        }

        var now = timeProvider.GetUtcNow();
        if (!IsDue(stored.Value, now))
        {
            return EntryOutcome.Deferred;
        }

        if (await IsLastActiveAdminAsync(stored.Value, now, cancellationToken))
        {
            return await RefuseAsync(schedule, cancellationToken);
        }

        await audit.WriteCommittedAsync(AppliedAudit(schedule));
        return await WriteLockAsync(schedule, stored, cancellationToken);
    }

    private async Task<EntryOutcome> WriteLockAsync(LockSchedule schedule, Versioned<User> initial, CancellationToken cancellationToken)
    {
        var current = initial;
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            var changed = current.Value;
            changed.Status = UserStatus.Locked;
            changed.ScheduledLockAt = null;
            var write = await users.ReplaceAsync(changed, current.ETag, cancellationToken);
            if (write == StoreWriteResult.Written)
            {
                return await FinishAsync(schedule, cancellationToken);
            }

            if (write == StoreWriteResult.NotFound)
            {
                return await RemoveIndexAsync(schedule, cancellationToken);
            }

            var reread = await users.GetAsync(schedule.UserId, cancellationToken);
            if (reread is null || reread.Value.ScheduledLockId != schedule.Id)
            {
                return await RemoveIndexAsync(schedule, cancellationToken);
            }

            if (reread.Value.Status == UserStatus.Locked)
            {
                return await FinishAsync(schedule, cancellationToken);
            }

            current = reread;
        }

        LogConflictExhausted(logger, schedule.Id);
        return EntryOutcome.Deferred;
    }

    private async Task<EntryOutcome> RefuseAsync(LockSchedule schedule, CancellationToken cancellationToken)
    {
        await audit.WriteCommittedAsync(NotAppliedAudit(schedule));
        return await ClearScheduleAsync(schedule, cancellationToken);
    }

    private async Task<EntryOutcome> ClearScheduleAsync(LockSchedule schedule, CancellationToken cancellationToken)
    {
        var current = await users.GetAsync(schedule.UserId, cancellationToken);
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            if (current is null || current.Value.ScheduledLockId != schedule.Id)
            {
                cache.Invalidate(schedule.UserId);
                return await RemoveIndexAsync(schedule, cancellationToken);
            }

            var changed = current.Value;
            changed.ScheduledLockId = null;
            changed.ScheduledLockAt = null;
            var write = await users.ReplaceAsync(changed, current.ETag, cancellationToken);
            if (write == StoreWriteResult.Written)
            {
                cache.Invalidate(schedule.UserId);
                await RemoveIndexAsync(schedule, cancellationToken);
                return EntryOutcome.Refused;
            }

            if (write == StoreWriteResult.NotFound)
            {
                return await RemoveIndexAsync(schedule, cancellationToken);
            }

            current = await users.GetAsync(schedule.UserId, cancellationToken);
        }

        LogConflictExhausted(logger, schedule.Id);
        return EntryOutcome.Deferred;
    }

    private async Task<EntryOutcome> FinishAsync(LockSchedule schedule, CancellationToken cancellationToken)
    {
        cache.Invalidate(schedule.UserId);
        await consequences.ApplyAsync(schedule.UserId, schedule.ScheduledBy, schedule.Category, null, cancellationToken);
        await schedules.DeleteAsync(schedule, cancellationToken);
        return EntryOutcome.Applied;
    }

    private async Task<EntryOutcome> RemoveIndexAsync(LockSchedule schedule, CancellationToken cancellationToken)
    {
        await schedules.DeleteAsync(schedule, cancellationToken);
        return EntryOutcome.Removed;
    }

    private async Task<bool> IsLastActiveAdminAsync(User target, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!target.IsAdmin)
        {
            return false;
        }

        var admins = await users.ListAdminsAsync(MaxAdminsChecked, cancellationToken);
        return !admins.Any(admin => admin.Id != target.Id && !UserLockRules.IsLockedAt(admin.Status, admin.ScheduledLockAt, now));
    }

    private static bool IsDue(User user, DateTimeOffset now) => user.ScheduledLockAt is { } lockAt && lockAt <= now;

    private static AdminAuditItem AppliedAudit(LockSchedule schedule) => new(
        AuditEventType.ScheduledLockApplied,
        schedule.ScheduledBy,
        OwnerId: null,
        TargetId: schedule.UserId,
        TransferId: null,
        ReasonCategory: schedule.Category.ToString(),
        Reason: LockScheduleText.Applied(schedule.LockAt, schedule.Reason),
        IpAddress: null);

    private static AdminAuditItem NotAppliedAudit(LockSchedule schedule) => new(
        AuditEventType.ScheduledLockFailed,
        schedule.ScheduledBy,
        OwnerId: null,
        TargetId: schedule.UserId,
        TransferId: null,
        ReasonCategory: schedule.Category.ToString(),
        Reason: LockScheduleText.NotApplied(schedule.LockAt, schedule.Reason),
        IpAddress: null);

    private async Task ReleaseLeaseAsync(Versioned<MaintenanceLease> lease, CancellationToken cancellationToken)
    {
        try
        {
            await leases.ReleaseAsync(lease.Value, lease.ETag, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogLeaseReleaseFailed(logger, exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Scheduled lock run skipped because another instance holds the lease")]
    private static partial void LogSkipped(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The scheduled lock lease was lost; this run stops")]
    private static partial void LogLeaseLost(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Scheduled lock {ScheduleId} could not be applied ({ExceptionType}); it is retried on the next run")]
    private static partial void LogEntryFailed(ILogger logger, Guid scheduleId, string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Scheduled lock {ScheduleId} kept conflicting with user writes; it is retried on the next run")]
    private static partial void LogConflictExhausted(ILogger logger, Guid scheduleId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The scheduled lock lease could not be released ({ExceptionType})")]
    private static partial void LogLeaseReleaseFailed(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Information, Message = "Scheduled locks: {Applied} applied, {Refused} refused, {Removed} removed, {Deferred} deferred, {Failed} failed")]
    private static partial void LogFinished(ILogger logger, int applied, int refused, int removed, int deferred, int failed);

    private enum EntryOutcome
    {
        Applied,
        Refused,
        Removed,
        Deferred,
    }

    private sealed class Tally
    {
        public int Applied { get; private set; }

        public int Refused { get; private set; }

        public int Removed { get; private set; }

        public int Deferred { get; private set; }

        public int Failed { get; set; }

        public void Record(EntryOutcome outcome)
        {
            switch (outcome)
            {
                case EntryOutcome.Applied:
                    Applied++;
                    break;
                case EntryOutcome.Refused:
                    Refused++;
                    break;
                case EntryOutcome.Removed:
                    Removed++;
                    break;
                default:
                    Deferred++;
                    break;
            }
        }

        public ScheduledLockRunResult ToResult(bool leaseLost) =>
            new(false, leaseLost, Applied, Refused, Removed, Deferred, Failed);
    }
}
