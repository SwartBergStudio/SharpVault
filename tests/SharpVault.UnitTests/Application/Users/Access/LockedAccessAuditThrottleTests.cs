// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using SharpVault.Application.Features.Users.Access;
using SharpVault.UnitTests.Support;

namespace SharpVault.UnitTests.Application.Users.Access;

[Collection(MapsterGlobalSettings.Name)]
public sealed class LockedAccessAuditThrottleTests
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    private static readonly DateTimeOffset Start = new(2027, 1, 4, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Throttle_AfterInterval_ClaimsAgain()
    {
        var clock = new FakeTimeProvider(Start);
        using var throttle = new LockedAccessAuditThrottle(Options.Create(new UserAccessOptions { DeniedAuditInterval = Interval }), clock);
        var userId = Guid.NewGuid();

        Assert.True(throttle.TryClaim(userId));
        Assert.False(throttle.TryClaim(userId));
        clock.Advance(Interval - TimeSpan.FromSeconds(1));
        Assert.False(throttle.TryClaim(userId));
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(throttle.TryClaim(userId));
    }

    [Fact]
    public void Throttle_OtherUserWithinInterval_ClaimsIndependently()
    {
        var clock = new FakeTimeProvider(Start);
        using var throttle = new LockedAccessAuditThrottle(Options.Create(new UserAccessOptions { DeniedAuditInterval = Interval }), clock);

        Assert.True(throttle.TryClaim(Guid.NewGuid()));
        Assert.True(throttle.TryClaim(Guid.NewGuid()));
    }
}
