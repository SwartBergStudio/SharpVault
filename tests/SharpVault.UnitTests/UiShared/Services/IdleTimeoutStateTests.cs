// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using SharpVault.UI.Shared.Services.Idle;

namespace SharpVault.UnitTests.UiShared.Services;

public sealed class IdleTimeoutStateTests
{
    [Theory]
    [InlineData(59)]
    [InlineData(28801)]
    public async Task IdleTimeoutState_OutOfRange_Ignored(int seconds)
    {
        var state = new IdleTimeoutState(Options.Create(new IdleLockOptions()));
        var changes = 0;
        state.Changed += () =>
        {
            changes++;
            return Task.CompletedTask;
        };

        await state.ApplyAsync(TimeSpan.FromSeconds(seconds));

        Assert.Equal(IdleLockOptions.DefaultTimeout, state.Timeout);
        Assert.Equal(0, changes);
    }

    [Fact]
    public async Task IdleTimeoutState_ValidValue_RaisesChanged()
    {
        var state = new IdleTimeoutState(Options.Create(new IdleLockOptions()));
        var changes = 0;
        state.Changed += () =>
        {
            changes++;
            return Task.CompletedTask;
        };

        await state.ApplyAsync(TimeSpan.FromMinutes(5));

        Assert.Equal(TimeSpan.FromMinutes(5), state.Timeout);
        Assert.Equal(1, changes);
    }
}
