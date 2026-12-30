// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.UnitTests.Support;
using SharpVault.Application.Common.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using SharpVault.Application.Features.Users.Scheduling;
using SharpVault.Infrastructure.Maintenance;

namespace SharpVault.UnitTests.Infrastructure.Maintenance;

public sealed class ScheduledLockServiceTests
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task ScheduledLockService_Disabled_DoesNothing()
    {
        var runner = Substitute.For<IScheduledLockRunner>();
        var time = new FakeTimeProvider();
        var service = new ScheduledLockService(
            runner,
            Options.Create(new ScheduledLockOptions { Enabled = false, InitialDelay = TimeSpan.Zero, Interval = Interval }),
            time,
            NullLogger<ScheduledLockService>.Instance, new SharpVaultMetrics(new TestMeterFactory()));
        var cancellationToken = TestContext.Current.CancellationToken;

        await service.StartAsync(cancellationToken);
        time.Advance(TimeSpan.FromHours(1));
        await service.StopAsync(cancellationToken);

        Assert.Equal(0, RunCount(runner));
    }

    [Fact]
    public async Task ScheduledLockService_RunThrows_TimerKeepsRunning()
    {
        var runner = Substitute.For<IScheduledLockRunner>();
        runner.RunOnceAsync(Arg.Any<CancellationToken>()).Returns(
            _ => Task.FromException<ScheduledLockRunResult>(new InvalidOperationException("storage down")),
            _ => Task.FromResult(ScheduledLockRunResult.Idle));
        var time = new FakeTimeProvider();
        var service = new ScheduledLockService(
            runner,
            Options.Create(new ScheduledLockOptions { InitialDelay = TimeSpan.Zero, Interval = Interval, LeaseDuration = TimeSpan.FromMinutes(2) }),
            time,
            NullLogger<ScheduledLockService>.Instance, new SharpVaultMetrics(new TestMeterFactory()));
        var cancellationToken = TestContext.Current.CancellationToken;

        await service.StartAsync(cancellationToken);
        var deadline = DateTimeOffset.UtcNow.AddSeconds(20);
        while (RunCount(runner) < 2 && DateTimeOffset.UtcNow < deadline)
        {
            time.Advance(Interval);
            await Task.Delay(10, cancellationToken);
        }

        await service.StopAsync(cancellationToken);

        Assert.True(RunCount(runner) >= 2);
    }

    private static int RunCount(IScheduledLockRunner runner) =>
        runner.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IScheduledLockRunner.RunOnceAsync));
}
