// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SharpVault.Application.Common.Exceptions;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.Transfers.Common;
using SharpVault.Application.Features.Vault.Common;
using SharpVault.Domain.Audit;
using SharpVault.Domain.Encryption;
using SharpVault.Domain.Maintenance;
using SharpVault.Domain.Transfers;

namespace SharpVault.Application.Features.KeyRotation;

public sealed partial class DataKeyRewrapper(
    IWrappingKeyProbe probe,
    IMaintenanceLeaseStore leases,
    IUserStore users,
    IWrappedKeyStore wrappedKeys,
    IEnvelopeEncryptor encryptor,
    ITransferJobStore transfers,
    IAuditLog auditLog,
    TimeProvider timeProvider,
    IOptions<KeyRewrapOptions> options,
    ILogger<DataKeyRewrapper> logger) : IDataKeyRewrapper
{
    public const string LeaseName = "data-key-rewrap";

    private const int UserPageSize = 100;
    private const int MaxRetiredTargets = 50;
    private const char RetiredTargetSeparator = '\n';

    private readonly string _holderId = Guid.NewGuid().ToString("D");

    public async Task<DataKeyRewrapResult> RunOnceAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var target = await probe.GetWrappingKeyIdAsync(cancellationToken);
        var state = await leases.GetAsync(LeaseName, cancellationToken);
        if (state is not null && IsRetired(state.Value, target))
        {
            LogOutdatedKeyVersion(logger, target);
            return DataKeyRewrapResult.Of(DataKeyRewrapOutcome.Outdated);
        }

        if (state is not null && IsIdle(state.Value, target, timeProvider.GetUtcNow(), settings.RecheckInterval))
        {
            return DataKeyRewrapResult.Of(DataKeyRewrapOutcome.Idle);
        }

        var acquired = await leases.TryAcquireAsync(LeaseName, _holderId, settings.LeaseDuration, cancellationToken);
        if (acquired is null)
        {
            LogSkipped(logger);
            return DataKeyRewrapResult.Of(DataKeyRewrapOutcome.Skipped);
        }

        var run = new RewrapRun(acquired, target, settings.LeaseDuration, settings.MaxKeysPerRun);
        var outcome = await ExecuteAndReleaseAsync(run, cancellationToken);
        LogFinished(logger, outcome, run.Rewrapped, run.Conflicts, run.Unreadable, run.SkippedOwners);
        return new DataKeyRewrapResult(outcome, run.Rewrapped, run.Conflicts, run.Unreadable, run.SkippedOwners);
    }

    private static bool IsRetired(MaintenanceLease lease, string target) => RetiredTargetsOf(lease).Contains(target, StringComparer.Ordinal);

    private static string[] RetiredTargetsOf(MaintenanceLease lease) =>
        lease.RetiredTargets?.Split(RetiredTargetSeparator, StringSplitOptions.RemoveEmptyEntries) ?? [];

    private static string? RetireEarlierTargets(MaintenanceLease lease, string target)
    {
        string?[] earlier = [.. RetiredTargetsOf(lease), lease.CompletedTarget, lease.RunTarget];
        var retired = earlier
            .OfType<string>()
            .Where(earlierTarget => earlierTarget != target)
            .Distinct(StringComparer.Ordinal)
            .TakeLast(MaxRetiredTargets)
            .ToList();
        return retired.Count == 0 ? null : string.Join(RetiredTargetSeparator, retired);
    }

    private static bool IsIdle(MaintenanceLease lease, string target, DateTimeOffset now, TimeSpan recheckInterval) =>
        lease.RunId is null
        && lease.CompletedTarget == target
        && lease.LastCompletedAt is { } completedAt
        && completedAt > now - recheckInterval;

    private async Task<DataKeyRewrapOutcome> ExecuteAndReleaseAsync(RewrapRun run, CancellationToken cancellationToken)
    {
        try
        {
            return await ExecuteAsync(run, cancellationToken);
        }
        finally
        {
            await ReleaseLeaseAsync(run, cancellationToken);
        }
    }

    private async Task<DataKeyRewrapOutcome> ExecuteAsync(RewrapRun run, CancellationToken cancellationToken)
    {
        if (IsRetired(run.State, run.Target))
        {
            LogOutdatedKeyVersion(logger, run.Target);
            return DataKeyRewrapOutcome.Outdated;
        }

        if (!await BeginPassAsync(run, cancellationToken))
        {
            return DataKeyRewrapOutcome.Stopped;
        }

        var outcome = await ScanSafelyAsync(run, cancellationToken);
        if (run.Lost || !await HoldAsync(run, cancellationToken))
        {
            return DataKeyRewrapOutcome.Stopped;
        }

        await WriteRunAuditAsync(run, cancellationToken);
        if (outcome == DataKeyRewrapOutcome.Finished)
        {
            await FinishPassAsync(run, cancellationToken);
        }

        return outcome;
    }

    private async Task<bool> BeginPassAsync(RewrapRun run, CancellationToken cancellationToken)
    {
        var lease = run.State;
        if (lease.RunId is null || lease.RunTarget != run.Target)
        {
            StartPass(lease, run.Target, timeProvider.GetUtcNow());
        }

        return await HoldAsync(run, cancellationToken);
    }

    private static void StartPass(MaintenanceLease lease, string target, DateTimeOffset now)
    {
        lease.RetiredTargets = RetireEarlierTargets(lease, target);
        lease.RunId = Guid.NewGuid();
        lease.RunTarget = target;
        lease.AfterUserId = null;
        lease.RunStartedAt = now;
        lease.PassRewrapped = 0;
        lease.PassConflicts = 0;
        lease.PassSkippedOwners = 0;
        lease.PassUnreadable = 0;
    }

    private async Task<bool> HoldAsync(RewrapRun run, CancellationToken cancellationToken)
    {
        var renewed = await leases.RenewAsync(run.State, run.Lease.ETag, run.LeaseDuration, cancellationToken);
        if (renewed is null)
        {
            run.Lost = true;
            LogLeaseLost(logger);
            return false;
        }

        run.Lease = renewed;
        return true;
    }

    private async Task<DataKeyRewrapOutcome> ScanSafelyAsync(RewrapRun run, CancellationToken cancellationToken)
    {
        try
        {
            return await ScanPassAsync(run, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogRunStopped(logger, exception.GetType().Name);
            return DataKeyRewrapOutcome.Stopped;
        }
    }

    private async Task<DataKeyRewrapOutcome> ScanPassAsync(RewrapRun run, CancellationToken cancellationToken)
    {
        var parties = await StartedTransferPartiesAsync(cancellationToken);
        while (true)
        {
            var page = await users.ListAsync(UserPageSize, run.State.AfterUserId, cancellationToken);
            foreach (var user in page.Users)
            {
                var outcome = await ProcessOwnerAsync(run, user.Id, parties.Contains(user.Id), cancellationToken);
                if (outcome != DataKeyRewrapOutcome.Finished)
                {
                    return outcome;
                }
            }

            if (page.Users.Count == 0 || page.NextAfterUserId is null)
            {
                return DataKeyRewrapOutcome.Finished;
            }

            if (!await HoldAsync(run, cancellationToken))
            {
                return DataKeyRewrapOutcome.Stopped;
            }

            if (run.BudgetReached)
            {
                return DataKeyRewrapOutcome.Partial;
            }
        }
    }

    private async Task<DataKeyRewrapOutcome> ProcessOwnerAsync(RewrapRun run, Guid owner, bool skipped, CancellationToken cancellationToken)
    {
        if (skipped)
        {
            run.SkipOwner(owner);
            return DataKeyRewrapOutcome.Finished;
        }

        var tally = new OwnerTally();
        var outcome = await RewrapOwnerAsync(run, owner, tally, cancellationToken);
        if (outcome == DataKeyRewrapOutcome.Finished)
        {
            run.FinishOwner(owner, tally);
        }

        return outcome;
    }

    private async Task<DataKeyRewrapOutcome> RewrapOwnerAsync(RewrapRun run, Guid owner, OwnerTally tally, CancellationToken cancellationToken)
    {
        string? token = null;
        while (true)
        {
            var page = await wrappedKeys.ListStaleAsync(owner, run.Target, token, cancellationToken);
            foreach (var row in page.Rows)
            {
                if (!await TryRewrapRowAsync(run, owner, row, tally, cancellationToken))
                {
                    return DataKeyRewrapOutcome.Stopped;
                }
            }

            if (page.Rows.Count > 0 && !await HoldAsync(run, cancellationToken))
            {
                return DataKeyRewrapOutcome.Stopped;
            }

            if (page.ContinuationToken is null)
            {
                return DataKeyRewrapOutcome.Finished;
            }

            if (run.BudgetReached)
            {
                return DataKeyRewrapOutcome.Partial;
            }

            token = page.ContinuationToken;
        }
    }

    private async Task<bool> TryRewrapRowAsync(RewrapRun run, Guid owner, WrappedKeyRow row, OwnerTally tally, CancellationToken cancellationToken)
    {
        if (row.Key.Value.Length == 0)
        {
            MarkUnreadable(owner, row, DecryptionFailureReason.MalformedWrappedKey, tally);
            return true;
        }

        WrappedDataKey rewrapped;
        try
        {
            rewrapped = await encryptor.RewrapDataKeyAsync(row.Key, cancellationToken);
        }
        catch (SecretDecryptionException exception)
        {
            MarkUnreadable(owner, row, exception.Reason, tally);
            return true;
        }

        if (!string.Equals(rewrapped.KeyId, run.Target, StringComparison.Ordinal))
        {
            LogVersionChanged(logger, run.Target, rewrapped.KeyId);
            return false;
        }

        if (rewrapped.Value.Length == 0)
        {
            MarkUnreadable(owner, row, DecryptionFailureReason.MalformedWrappedKey, tally);
            return true;
        }

        var write = await wrappedKeys.ReplaceWrappedKeyAsync(owner, row, rewrapped, cancellationToken);
        if (write == StoreWriteResult.Written)
        {
            run.RecordRewrapped();
        }
        else
        {
            tally.Conflicts++;
        }

        return true;
    }

    private void MarkUnreadable(Guid owner, WrappedKeyRow row, DecryptionFailureReason reason, OwnerTally tally)
    {
        tally.Unreadable++;
        LogRowUnreadable(logger, owner, row.Kind, reason);
    }

    private async Task<HashSet<Guid>> StartedTransferPartiesAsync(CancellationToken cancellationToken)
    {
        var parties = new HashSet<Guid>();
        var markers = await transfers.ListActiveAsync(cancellationToken);
        foreach (var marker in markers)
        {
            var job = await transfers.GetAsync(marker.TransferId, cancellationToken);
            if (job is null || IsStarted(job.Value))
            {
                parties.Add(marker.SourceUserId);
                parties.Add(marker.TargetUserId);
            }
        }

        return parties;
    }

    private static bool IsStarted(TransferJob job) => job.StartedAt is not null && !TransferRules.IsFinal(job.State);

    private async Task WriteRunAuditAsync(RewrapRun run, CancellationToken cancellationToken)
    {
        if (run.Rewrapped + run.Unreadable + run.Conflicts == 0)
        {
            return;
        }

        var reason = KeyRewrapText.Summary(run.Rewrapped, run.Conflicts, run.Unreadable, run.SkippedOwners, run.Target);
        await AppendAsync(AuditEventType.DataKeysRewrapped, reason, run.Target, cancellationToken);
    }

    private async Task FinishPassAsync(RewrapRun run, CancellationToken cancellationToken)
    {
        var state = run.State;
        var parties = await StartedTransferPartiesAsync(cancellationToken);
        var rewrapped = state.PassRewrapped ?? 0;
        var unreadable = state.PassUnreadable ?? 0;
        var conflicts = state.PassConflicts ?? 0;
        var skippedOwners = state.PassSkippedOwners ?? 0;
        var complete = conflicts == 0 && skippedOwners == 0 && parties.Count == 0;
        var wasRecheck = state.CompletedTarget == run.Target;

        if (complete && (!wasRecheck || rewrapped > 0 || unreadable > 0))
        {
            var eventType = unreadable == 0 ? AuditEventType.DataKeyRewrapCompleted : AuditEventType.DataKeyRewrapIncomplete;
            var reason = unreadable == 0 ? KeyRewrapText.AllUseCurrent(run.Target) : KeyRewrapText.Incomplete(unreadable);
            await AppendAsync(eventType, reason, run.Target, cancellationToken);
        }

        state.CompletedTarget = complete ? run.Target : null;
        state.LastCompletedAt = timeProvider.GetUtcNow();
        state.RunId = null;
        state.AfterUserId = null;
    }

    private async Task AppendAsync(AuditEventType eventType, string reason, string targetKeyId, CancellationToken cancellationToken)
    {
        var entry = new AuditEntry
        {
            Id = Guid.NewGuid(),
            EventType = eventType,
            ActorId = AuditActors.System,
            TargetId = targetKeyId,
            OccurredAt = timeProvider.GetUtcNow(),
            Reason = reason,
        };

        using var timeout = new CancellationTokenSource(VaultLimits.CommittedAuditTimeout, timeProvider);
        try
        {
            await auditLog.AppendAsync(entry, timeout.Token);
        }
        catch (Exception exception)
        {
            LogAuditFailed(logger, eventType, targetKeyId, exception.GetType().Name);
            throw;
        }
    }

    private async Task ReleaseLeaseAsync(RewrapRun run, CancellationToken cancellationToken)
    {
        if (run.Lost)
        {
            return;
        }

        try
        {
            await leases.ReleaseAsync(run.State, run.Lease.ETag, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogLeaseReleaseFailed(logger, exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Data key rewrap skipped because another instance holds the lease")]
    private static partial void LogSkipped(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The data key rewrap lease was lost; this run stops without further writes")]
    private static partial void LogLeaseLost(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A wrapped key of owner {OwnerId} ({RowKind}) could not be rewrapped ({Reason}); it keeps its older key")]
    private static partial void LogRowUnreadable(ILogger logger, Guid ownerId, WrappedKeyRowKind rowKind, DecryptionFailureReason reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The wrapping key version changed from {TargetKeyId} to {ReturnedKeyId} during a rewrap run; the run stops and the next run starts a new pass")]
    private static partial void LogVersionChanged(ILogger logger, string targetKeyId, string returnedKeyId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "This instance still wraps with the older key version {TargetKeyId}, so it does not rewrap data keys until its next key refresh; if this warning is still logged after two refresh intervals, check its access to the key")]
    private static partial void LogOutdatedKeyVersion(ILogger logger, string targetKeyId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Data key rewrap stopped ({ExceptionType}); its checkpoint is kept")]
    private static partial void LogRunStopped(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The data key rewrap lease could not be released ({ExceptionType})")]
    private static partial void LogLeaseReleaseFailed(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Error, Message = "Audit write failed for {EventType} on key {TargetKeyId} ({ExceptionType})")]
    private static partial void LogAuditFailed(ILogger logger, AuditEventType eventType, string targetKeyId, string exceptionType);

    [LoggerMessage(Level = LogLevel.Information, Message = "Data key rewrap ended as {Outcome}: {Rewrapped} rewrapped, {Conflicts} conflicts, {Unreadable} unreadable, {SkippedOwners} owners skipped")]
    private static partial void LogFinished(ILogger logger, DataKeyRewrapOutcome outcome, int rewrapped, int conflicts, int unreadable, int skippedOwners);

    private sealed class OwnerTally
    {
        public int Conflicts { get; set; }

        public int Unreadable { get; set; }
    }

    private sealed class RewrapRun(Versioned<MaintenanceLease> acquired, string target, TimeSpan leaseDuration, int maxKeysPerRun)
    {
        public Versioned<MaintenanceLease> Lease { get; set; } = acquired;

        public string Target { get; } = target;

        public TimeSpan LeaseDuration { get; } = leaseDuration;

        public bool Lost { get; set; }

        public int Rewrapped { get; private set; }

        public int Conflicts { get; private set; }

        public int Unreadable { get; private set; }

        public int SkippedOwners { get; private set; }

        public MaintenanceLease State => Lease.Value;

        public bool BudgetReached => Rewrapped >= maxKeysPerRun;

        public void RecordRewrapped()
        {
            Rewrapped++;
            State.PassRewrapped = (State.PassRewrapped ?? 0) + 1;
        }

        public void SkipOwner(Guid owner)
        {
            SkippedOwners++;
            State.PassSkippedOwners = (State.PassSkippedOwners ?? 0) + 1;
            State.AfterUserId = owner;
        }

        public void FinishOwner(Guid owner, OwnerTally tally)
        {
            Conflicts += tally.Conflicts;
            Unreadable += tally.Unreadable;
            State.PassConflicts = (State.PassConflicts ?? 0) + tally.Conflicts;
            State.PassUnreadable = (State.PassUnreadable ?? 0) + tally.Unreadable;
            State.AfterUserId = owner;
        }
    }
}
