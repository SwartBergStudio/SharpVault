// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Diagnostics.Metrics;
using SharpVault.Domain.Audit;
using SharpVault.Domain.Transfers;

namespace SharpVault.Application.Common.Diagnostics;

public sealed class SharpVaultMetrics
{
    public const string MeterName = "SharpVault";

    private const string UnknownTag = "unknown";
    private const string EventKey = "event";
    private const string OutcomeKey = "outcome";
    private const string JobKey = "job";
    private const string StateKey = "state";
    private const string WrittenOutcome = "written";
    private const string FailedOutcome = "failed";
    private const string CompletedOutcome = "completed";
    private const string AdoptedOutcome = "adopted";
    private const string UnchangedOutcome = "unchanged";

    private readonly Counter<long> _auditEntries;
    private readonly Counter<long> _jobRuns;
    private readonly Counter<long> _transferStepFailures;
    private readonly Counter<long> _revealLimitRejections;
    private readonly Counter<long> _revealLimitStoreFailures;
    private readonly Counter<long> _keyVaultRefreshes;

    public SharpVaultMetrics(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);

        var meter = meterFactory.Create(MeterName);
        _auditEntries = meter.CreateCounter<long>("sharpvault.audit.entries");
        _jobRuns = meter.CreateCounter<long>("sharpvault.job.runs");
        _transferStepFailures = meter.CreateCounter<long>("sharpvault.transfer.step_failures");
        _revealLimitRejections = meter.CreateCounter<long>("sharpvault.reveal_limit.rejections");
        _revealLimitStoreFailures = meter.CreateCounter<long>("sharpvault.reveal_limit.store_failures");
        _keyVaultRefreshes = meter.CreateCounter<long>("sharpvault.keyvault.refreshes");
    }

    public void AuditEntryWritten(AuditEventType eventType) =>
        _auditEntries.Add(1, Tag(EventKey, EnumName(eventType)), Tag(OutcomeKey, WrittenOutcome));

    public void AuditEntryFailed(AuditEventType eventType) =>
        _auditEntries.Add(1, Tag(EventKey, EnumName(eventType)), Tag(OutcomeKey, FailedOutcome));

    public void JobRunCompleted(BackgroundJobNames job) =>
        _jobRuns.Add(1, Tag(JobKey, job.ToTag()), Tag(OutcomeKey, CompletedOutcome));

    public void JobRunFailed(BackgroundJobNames job) =>
        _jobRuns.Add(1, Tag(JobKey, job.ToTag()), Tag(OutcomeKey, FailedOutcome));

    public void TransferStepFailed(TransferState state) =>
        _transferStepFailures.Add(1, Tag(StateKey, EnumName(state)));

    public void RevealLimitRejected() => _revealLimitRejections.Add(1);

    public void RevealLimitStoreFailed() => _revealLimitStoreFailures.Add(1);

    public void KeyVaultRefreshAdopted() => _keyVaultRefreshes.Add(1, Tag(OutcomeKey, AdoptedOutcome));

    public void KeyVaultRefreshUnchanged() => _keyVaultRefreshes.Add(1, Tag(OutcomeKey, UnchangedOutcome));

    public void KeyVaultRefreshFailed() => _keyVaultRefreshes.Add(1, Tag(OutcomeKey, FailedOutcome));

    private static KeyValuePair<string, object?> Tag(string key, string value) => new(key, value);

    private static string EnumName<TEnum>(TEnum value) where TEnum : struct, Enum =>
        Enum.IsDefined(value) ? value.ToString() : UnknownTag;
}
