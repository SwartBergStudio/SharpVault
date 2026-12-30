// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using SharpVault.Application.Common.Diagnostics;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Features.KeyRotation;
using SharpVault.Application.Features.OneTimeLinks.Common;
using SharpVault.Application.Features.Transfers.Common;
using SharpVault.Application.Features.Transfers.Job;
using SharpVault.Application.Features.Users.Scheduling;
using SharpVault.Application.Features.Vault.RecycleBin;
using SharpVault.Infrastructure.Maintenance;
using SharpVault.Infrastructure.Transfers;
using SharpVault.Infrastructure.Users;
using SharpVault.UnitTests.Support.Diagnostics;

namespace SharpVault.UnitTests.Infrastructure.Maintenance;

[Collection(nameof(JobRunMetricsTests))]
public sealed class JobRunMetricsTests : IDisposable
{
    private const string JobInstrument = "sharpvault.job.runs";
    private const string JobKey = "job";
    private const string OutcomeKey = "outcome";
    private const string CompletedOutcome = "completed";
    private const string FailedOutcome = "failed";
    private static readonly TimeSpan Forever = TimeSpan.FromHours(1);
    private static readonly TimeSpan WaitBound = TimeSpan.FromSeconds(10);

    public enum JobBehaviour
    {
        Succeed,
        Throw,
        Block,
    }

    private readonly CapturingMeterFactory _meters = new();
    private readonly MetricCapture _capture;
    private readonly SharpVaultMetrics _metrics;

    public JobRunMetricsTests()
    {
        _capture = new MetricCapture(_meters);
        _metrics = new SharpVaultMetrics(_meters);
    }

    public static TheoryData<BackgroundJobNames> ServiceJobs => new()
    {
        BackgroundJobNames.RecycleBinPurge,
        BackgroundJobNames.TransferJobs,
        BackgroundJobNames.OneTimeLinkPurge,
        BackgroundJobNames.ScheduledLocks,
        BackgroundJobNames.DataKeyRewrap,
        BackgroundJobNames.SessionRevocationPurge,
        BackgroundJobNames.RevealCounterPurge,
    };

    [Theory]
    [MemberData(nameof(ServiceJobs))]
    public async Task JobService_RunCompletes_CountsCompletedOnly(BackgroundJobNames job)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var service = CreateService(job, JobBehaviour.Succeed, new TaskCompletionSource());

        await service.StartAsync(cancellationToken);
        await WaitForAsync(() => Count(job, CompletedOutcome) >= 1);
        await service.StopAsync(cancellationToken);

        Assert.Equal(1, Count(job, CompletedOutcome));
        Assert.Equal(0, Count(job, FailedOutcome));
    }

    [Theory]
    [MemberData(nameof(ServiceJobs))]
    public async Task JobService_RunThrows_CountsFailedOnly(BackgroundJobNames job)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var service = CreateService(job, JobBehaviour.Throw, new TaskCompletionSource());

        await service.StartAsync(cancellationToken);
        await WaitForAsync(() => Count(job, FailedOutcome) >= 1);
        await service.StopAsync(cancellationToken);

        Assert.Equal(1, Count(job, FailedOutcome));
        Assert.Equal(0, Count(job, CompletedOutcome));
    }

    [Theory]
    [MemberData(nameof(ServiceJobs))]
    public async Task JobService_HostStopDuringRun_CountsNothing(BackgroundJobNames job)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var started = new TaskCompletionSource();
        var service = CreateService(job, JobBehaviour.Block, started);

        await service.StartAsync(cancellationToken);
        await started.Task.WaitAsync(WaitBound, cancellationToken);
        await service.StopAsync(cancellationToken);

        Assert.Equal(0, Count(job, CompletedOutcome));
        Assert.Equal(0, Count(job, FailedOutcome));
    }

    public void Dispose()
    {
        _capture.Dispose();
        _meters.Dispose();
    }

    private long Count(BackgroundJobNames job, string outcome) =>
        _capture.Sum(JobInstrument, MetricCapture.Tag(JobKey, job.ToTag()), MetricCapture.Tag(OutcomeKey, outcome));

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTimeOffset.UtcNow + WaitBound;
        while (!condition())
        {
            if (DateTimeOffset.UtcNow > deadline)
            {
                throw new TimeoutException("The job run was not recorded in time.");
            }

            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    private BackgroundService CreateService(BackgroundJobNames job, JobBehaviour behaviour, TaskCompletionSource started) => job switch
    {
        BackgroundJobNames.RecycleBinPurge => CreateRecycleBinPurge(behaviour, started),
        BackgroundJobNames.TransferJobs => CreateTransferJobs(behaviour, started),
        BackgroundJobNames.OneTimeLinkPurge => CreateOneTimeLinkPurge(behaviour, started),
        BackgroundJobNames.ScheduledLocks => CreateScheduledLocks(behaviour, started),
        BackgroundJobNames.DataKeyRewrap => CreateDataKeyRewrap(behaviour, started),
        BackgroundJobNames.SessionRevocationPurge => CreateSessionRevocationPurge(behaviour, started),
        BackgroundJobNames.RevealCounterPurge => CreateRevealQuotaPurge(behaviour, started),
        _ => throw new ArgumentOutOfRangeException(nameof(job), job, "No service is registered for this job."),
    };

    private RecycleBinPurgeService CreateRecycleBinPurge(JobBehaviour behaviour, TaskCompletionSource started)
    {
        var purger = Substitute.For<IRecycleBinPurger>();
        purger.PurgeExpiredAsync(Arg.Any<CancellationToken>())
            .Returns(call => RunAsync<RecycleBinPurgeResult>(behaviour, started, call.Arg<CancellationToken>()));
        return new RecycleBinPurgeService(
            purger,
            Options.Create(new RecycleBinPurgeOptions { Enabled = true, InitialDelay = TimeSpan.Zero, Interval = Forever }),
            TimeProvider.System,
            NullLogger<RecycleBinPurgeService>.Instance,
            _metrics);
    }

    private TransferJobService CreateTransferJobs(JobBehaviour behaviour, TaskCompletionSource started)
    {
        var runner = Substitute.For<ITransferJobRunner>();
        runner.RunOnceAsync(Arg.Any<CancellationToken>())
            .Returns(call => RunAsync<TransferRunResult>(behaviour, started, call.Arg<CancellationToken>()));
        var signal = Substitute.For<ITransferJobSignal>();
        signal.WaitAsync(Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(call => RunAsync<bool>(JobBehaviour.Block, started, call.Arg<CancellationToken>()));
        return new TransferJobService(
            runner,
            signal,
            Options.Create(new TransferOptions { Enabled = true, PollInterval = Forever }),
            NullLogger<TransferJobService>.Instance,
            _metrics);
    }

    private OneTimeLinkPurgeService CreateOneTimeLinkPurge(JobBehaviour behaviour, TaskCompletionSource started)
    {
        var purger = Substitute.For<IOneTimeLinkPurger>();
        purger.PurgeExpiredAsync(Arg.Any<CancellationToken>())
            .Returns(call => RunAsync(behaviour, started, call.Arg<CancellationToken>()));
        return new OneTimeLinkPurgeService(
            purger,
            Options.Create(new OneTimeLinkOptions { PurgeEnabled = true, PurgeInitialDelay = TimeSpan.Zero, PurgeInterval = Forever }),
            TimeProvider.System,
            NullLogger<OneTimeLinkPurgeService>.Instance,
            _metrics);
    }

    private ScheduledLockService CreateScheduledLocks(JobBehaviour behaviour, TaskCompletionSource started)
    {
        var runner = Substitute.For<IScheduledLockRunner>();
        runner.RunOnceAsync(Arg.Any<CancellationToken>())
            .Returns(call => RunAsync<ScheduledLockRunResult>(behaviour, started, call.Arg<CancellationToken>()));
        return new ScheduledLockService(
            runner,
            Options.Create(new ScheduledLockOptions { Enabled = true, InitialDelay = TimeSpan.Zero, Interval = Forever }),
            TimeProvider.System,
            NullLogger<ScheduledLockService>.Instance,
            _metrics);
    }

    private KeyRewrapService CreateDataKeyRewrap(JobBehaviour behaviour, TaskCompletionSource started)
    {
        var rewrapper = Substitute.For<IDataKeyRewrapper>();
        rewrapper.RunOnceAsync(Arg.Any<CancellationToken>())
            .Returns(call => RunAsync<DataKeyRewrapResult>(behaviour, started, call.Arg<CancellationToken>()));
        return new KeyRewrapService(
            rewrapper,
            Options.Create(new KeyRewrapOptions { Enabled = true, InitialDelay = TimeSpan.Zero, Interval = Forever }),
            TimeProvider.System,
            NullLogger<KeyRewrapService>.Instance,
            _metrics);
    }

    private SessionRevocationPurgeService CreateSessionRevocationPurge(JobBehaviour behaviour, TaskCompletionSource started)
    {
        var ledger = Substitute.For<ISessionRevocationLedger>();
        ledger.PurgeExpiredAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(call => RunAsync<int>(behaviour, started, call.Arg<CancellationToken>()));
        return new SessionRevocationPurgeService(
            ledger,
            Options.Create(new RecycleBinPurgeOptions { Enabled = true, InitialDelay = TimeSpan.Zero, Interval = Forever }),
            TimeProvider.System,
            NullLogger<SessionRevocationPurgeService>.Instance,
            _metrics);
    }

    private RevealQuotaPurgeService CreateRevealQuotaPurge(JobBehaviour behaviour, TaskCompletionSource started)
    {
        var quotaStore = Substitute.For<IRevealQuotaStore>();
        quotaStore.PurgeExpiredAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(call => RunAsync<int>(behaviour, started, call.Arg<CancellationToken>()));
        return new RevealQuotaPurgeService(
            quotaStore,
            Options.Create(new RecycleBinPurgeOptions { Enabled = true, InitialDelay = TimeSpan.Zero, Interval = Forever }),
            TimeProvider.System,
            NullLogger<RevealQuotaPurgeService>.Instance,
            _metrics);
    }

    private static async Task<T> RunAsync<T>(JobBehaviour behaviour, TaskCompletionSource started, CancellationToken cancellationToken)
    {
        await RunAsync(behaviour, started, cancellationToken);
        return default!;
    }

    private static async Task RunAsync(JobBehaviour behaviour, TaskCompletionSource started, CancellationToken cancellationToken)
    {
        started.TrySetResult();
        switch (behaviour)
        {
            case JobBehaviour.Throw:
                throw new InvalidOperationException("storage unavailable");
            case JobBehaviour.Block:
                await Task.Delay(Timeout.Infinite, cancellationToken);
                break;
            default:
                break;
        }
    }
}
