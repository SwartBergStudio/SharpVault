// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.KeyRotation;
using SharpVault.Domain.Maintenance;

namespace SharpVault.UnitTests.Application.KeyRotation;

public sealed class DataKeyRewrapperTests
{
    private const string Current = "https://kv.test/keys/kek/v2";
    private const string Retired = "https://kv.test/keys/kek/v1";

    private static readonly DateTimeOffset Now = new(2027, 1, 4, 8, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _time = new(Now);
    private readonly IWrappingKeyProbe _probe = Substitute.For<IWrappingKeyProbe>();
    private readonly IMaintenanceLeaseStore _leases = Substitute.For<IMaintenanceLeaseStore>();
    private readonly IUserStore _users = Substitute.For<IUserStore>();

    [Fact]
    public async Task DataKeyRewrapper_Idle_NoLeaseNoScan()
    {
        _probe.GetWrappingKeyIdAsync(Arg.Any<CancellationToken>()).Returns(Current);
        var lease = new MaintenanceLease { CompletedTarget = Current, LastCompletedAt = Now.AddHours(-1) };
        _leases.GetAsync(DataKeyRewrapper.LeaseName, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<Versioned<MaintenanceLease>?>(new Versioned<MaintenanceLease>(lease, "etag")));

        var result = await Build().RunOnceAsync(TestContext.Current.CancellationToken);

        Assert.Equal(DataKeyRewrapOutcome.Idle, result.Outcome);
        await _leases.DidNotReceive().TryAcquireAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>());
        await _users.DidNotReceive().ListAsync(Arg.Any<int>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task DataKeyRewrapper_RetiredTarget_ReturnsOutdatedWithoutLeaseWrite()
    {
        _probe.GetWrappingKeyIdAsync(Arg.Any<CancellationToken>()).Returns(Retired);
        var lease = new MaintenanceLease { CompletedTarget = Current, RetiredTargets = Retired };
        _leases.GetAsync(DataKeyRewrapper.LeaseName, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<Versioned<MaintenanceLease>?>(new Versioned<MaintenanceLease>(lease, "etag")));

        var result = await Build().RunOnceAsync(TestContext.Current.CancellationToken);

        Assert.Equal(DataKeyRewrapOutcome.Outdated, result.Outcome);
        await _leases.DidNotReceive().TryAcquireAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>());
        await _leases.DidNotReceive().RenewAsync(Arg.Any<MaintenanceLease>(), Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>());
        await _leases.DidNotReceive().ReleaseAsync(Arg.Any<MaintenanceLease>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DataKeyRewrapper_LeaseHeldElsewhere_ReturnsSkippedWithoutScan()
    {
        _probe.GetWrappingKeyIdAsync(Arg.Any<CancellationToken>()).Returns(Current);
        _leases.GetAsync(DataKeyRewrapper.LeaseName, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<Versioned<MaintenanceLease>?>(null));
        _leases.TryAcquireAsync(DataKeyRewrapper.LeaseName, Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<Versioned<MaintenanceLease>?>(null));

        var result = await Build().RunOnceAsync(TestContext.Current.CancellationToken);

        Assert.Equal(DataKeyRewrapOutcome.Skipped, result.Outcome);
        await _users.DidNotReceive().ListAsync(Arg.Any<int>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    private DataKeyRewrapper Build() => new(
        _probe,
        _leases,
        _users,
        Substitute.For<IWrappedKeyStore>(),
        Substitute.For<IEnvelopeEncryptor>(),
        Substitute.For<ITransferJobStore>(),
        Substitute.For<IAuditLog>(),
        _time,
        Options.Create(new KeyRewrapOptions()),
        NullLogger<DataKeyRewrapper>.Instance);
}
