// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Common.Diagnostics;
using SharpVault.Domain.Audit;
using SharpVault.Domain.Transfers;
using SharpVault.UnitTests.Support.Diagnostics;

namespace SharpVault.UnitTests.Application.Common.Diagnostics;

[Collection(nameof(SharpVaultMetricsTests))]
public sealed class SharpVaultMetricsTests : IDisposable
{
    private const string AuditInstrument = "sharpvault.audit.entries";
    private const string JobInstrument = "sharpvault.job.runs";
    private const string TransferInstrument = "sharpvault.transfer.step_failures";
    private const string UnknownTag = "unknown";
    private const string EventKey = "event";
    private const string OutcomeKey = "outcome";
    private const string JobKey = "job";
    private const string StateKey = "state";
    private const string WrittenOutcome = "written";
    private const string FailedOutcome = "failed";
    private const string CompletedOutcome = "completed";

    private static readonly int UndefinedValue = int.MaxValue;

    private readonly CapturingMeterFactory _meters = new();
    private readonly MetricCapture _capture;
    private readonly SharpVaultMetrics _metrics;

    public SharpVaultMetricsTests()
    {
        _capture = new MetricCapture(_meters);
        _metrics = new SharpVaultMetrics(_meters);
    }

    [Fact]
    [Trait("Category", "Security")]
    public void Metrics_EveryInstrument_UsesOnlyAllowedTagKeysAndValues()
    {
        DriveEveryInstrumentIncludingUndefinedValues();

        Assert.NotEmpty(_capture.Measurements);
        var allowedValues = AllowedTagValues();
        foreach (var measurement in _capture.Measurements)
        {
            Assert.All(measurement.Tags, tag =>
            {
                Assert.Contains(tag.Key, new[] { EventKey, OutcomeKey, JobKey, StateKey });
                Assert.Contains((string?)tag.Value, allowedValues);
            });
        }
    }

    [Fact]
    [Trait("Category", "Security")]
    public void Metrics_UndefinedAuditEvent_TagsAsUnknown()
    {
        _metrics.AuditEntryWritten((AuditEventType)UndefinedValue);

        Assert.Equal(1, _capture.Sum(AuditInstrument, MetricCapture.Tag(EventKey, UnknownTag), MetricCapture.Tag(OutcomeKey, WrittenOutcome)));
    }

    [Fact]
    [Trait("Category", "Security")]
    public void Metrics_UndefinedTransferState_TagsAsUnknown()
    {
        _metrics.TransferStepFailed((TransferState)UndefinedValue);

        Assert.Equal(1, _capture.Sum(TransferInstrument, MetricCapture.Tag(StateKey, UnknownTag)));
    }

    [Fact]
    [Trait("Category", "Security")]
    public void Metrics_UndefinedJobName_TagsAsUnknown()
    {
        _metrics.JobRunCompleted((BackgroundJobNames)UndefinedValue);

        Assert.Equal(1, _capture.Sum(JobInstrument, MetricCapture.Tag(JobKey, UnknownTag), MetricCapture.Tag(OutcomeKey, CompletedOutcome)));
    }

    public void Dispose()
    {
        _capture.Dispose();
        _meters.Dispose();
    }

    private void DriveEveryInstrumentIncludingUndefinedValues()
    {
        foreach (var eventType in Enum.GetValues<AuditEventType>().Append((AuditEventType)UndefinedValue))
        {
            _metrics.AuditEntryWritten(eventType);
            _metrics.AuditEntryFailed(eventType);
        }

        foreach (var job in Enum.GetValues<BackgroundJobNames>().Append((BackgroundJobNames)UndefinedValue))
        {
            _metrics.JobRunCompleted(job);
            _metrics.JobRunFailed(job);
        }

        foreach (var state in Enum.GetValues<TransferState>().Append((TransferState)UndefinedValue))
        {
            _metrics.TransferStepFailed(state);
        }

        _metrics.RevealLimitRejected();
        _metrics.RevealLimitStoreFailed();
        _metrics.KeyVaultRefreshAdopted();
        _metrics.KeyVaultRefreshUnchanged();
        _metrics.KeyVaultRefreshFailed();
    }

    private static HashSet<string?> AllowedTagValues()
    {
        var values = new HashSet<string?>(StringComparer.Ordinal)
        {
            UnknownTag, WrittenOutcome, FailedOutcome, CompletedOutcome, "adopted", "unchanged",
        };
        values.UnionWith(Enum.GetNames<AuditEventType>());
        values.UnionWith(Enum.GetNames<TransferState>());
        values.UnionWith(Enum.GetValues<BackgroundJobNames>().Select(job => job.ToTag()));
        return values;
    }
}
