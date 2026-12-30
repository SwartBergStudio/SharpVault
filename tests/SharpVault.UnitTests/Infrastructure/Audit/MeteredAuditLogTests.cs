// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using AutoFixture;
using NSubstitute;
using SharpVault.Application.Common.Diagnostics;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Domain.Audit;
using SharpVault.Infrastructure.Audit;
using SharpVault.UnitTests.Support.Diagnostics;

namespace SharpVault.UnitTests.Infrastructure.Audit;

[Collection(nameof(MeteredAuditLogTests))]
public sealed class MeteredAuditLogTests : IDisposable
{
    private const string AuditInstrument = "sharpvault.audit.entries";
    private const string EventKey = "event";
    private const string OutcomeKey = "outcome";

    private readonly IAuditLog _inner = Substitute.For<IAuditLog>();
    private readonly CapturingMeterFactory _meters = new();
    private readonly MetricCapture _capture;
    private readonly MeteredAuditLog _log;

    public MeteredAuditLogTests()
    {
        _capture = new MetricCapture(_meters);
        _log = new MeteredAuditLog(_inner, new SharpVaultMetrics(_meters));
    }

    [Fact]
    public async Task MeteredAuditLog_Insert_CountsWrittenWithEventName()
    {
        await _log.AppendAsync(NewEntry(AuditEventType.SecretCreated), TestContext.Current.CancellationToken);

        Assert.Equal(1, _capture.Sum(AuditInstrument, MetricCapture.Tag(EventKey, nameof(AuditEventType.SecretCreated)), MetricCapture.Tag(OutcomeKey, "written")));
        Assert.Equal(0, _capture.Sum(AuditInstrument, MetricCapture.Tag(OutcomeKey, "failed")));
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task MeteredAuditLog_InsertThrows_CountsFailedAndRethrows()
    {
        var failure = new InvalidOperationException("storage unavailable");
        _inner.AppendAsync(Arg.Any<AuditEntry>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromException(failure));

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _log.AppendAsync(NewEntry(AuditEventType.SecretShared), TestContext.Current.CancellationToken));

        Assert.Same(failure, thrown);
        Assert.Equal(1, _capture.Sum(AuditInstrument, MetricCapture.Tag(EventKey, nameof(AuditEventType.SecretShared)), MetricCapture.Tag(OutcomeKey, "failed")));
        Assert.Equal(0, _capture.Sum(AuditInstrument, MetricCapture.Tag(OutcomeKey, "written")));
    }

    public void Dispose()
    {
        _capture.Dispose();
        _meters.Dispose();
    }

    private static AuditEntry NewEntry(AuditEventType eventType) =>
        new Fixture().Build<AuditEntry>().With(entry => entry.EventType, eventType).Create();
}
