// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Features.Users.Scheduling;
using SharpVault.UI.Shared.Components.Users;

namespace SharpVault.UnitTests.UiShared.Users;

public sealed class LockAtInputTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 4, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void LockAtInput_LeadLimits_MatchServerLimits()
    {
        Assert.Equal(LockScheduleLimits.MinDelay, LockAtInput.MinimumLead);
        Assert.Equal(LockScheduleLimits.MaxDelay, LockAtInput.MaximumLead);
    }

    [Theory]
    [InlineData("2027-01-04 08:04", false)]
    [InlineData("2027-01-04 08:05", true)]
    [InlineData("2028-01-04 08:00", true)]
    [InlineData("2028-01-04 08:01", false)]
    [InlineData("2027-01-04 08:05:00", false)]
    public void LockAtInput_ProblemOf_AcceptsOnlyTheAllowedWindow(string text, bool accepted)
    {
        var problem = LockAtInput.ProblemOf(text, Now);

        Assert.Equal(accepted, problem is null);
    }

    [Fact]
    public void LockAtInput_TryParse_ReadsTheTextAsUtc()
    {
        Assert.True(LockAtInput.TryParse("2027-01-31 17:00", out var lockAt));

        Assert.Equal(new DateTimeOffset(2027, 1, 31, 17, 0, 0, TimeSpan.Zero), lockAt);
    }
}
