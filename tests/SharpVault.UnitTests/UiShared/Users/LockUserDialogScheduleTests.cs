// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MudBlazor;
using SharpVault.Dtos.Users;
using SharpVault.UI.Shared.Components.Users;
using SharpVault.UnitTests.Support.Theme;

namespace SharpVault.UnitTests.UiShared.Users;

public sealed class LockUserDialogScheduleTests : ShellTestContext
{
    private const string LongEnoughReason = "Left the company, access removed";

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2027, 1, 4, 8, 0, 0, TimeSpan.Zero));
    private LockDialogResult? _confirmed;
    private IRenderedComponent<MudDialogProvider> _provider = default!;

    public LockUserDialogScheduleTests()
    {
        Services.AddSingleton<TimeProvider>(_clock);
    }

    private void RenderOpen(ReasonCategoryDto? initialCategory)
    {
        _provider = RenderDialogProviders();
        Render<LockUserDialog>(parameters => parameters
            .Add(dialog => dialog.Open, true)
            .Add(dialog => dialog.Mode, LockDialogMode.Lock)
            .Add(dialog => dialog.InitialCategory, initialCategory)
            .Add(dialog => dialog.OnConfirm, EventCallback.Factory.Create<LockDialogResult>(this, result => _confirmed = result)));
    }

    [Fact]
    public void Lock_LeftCompanyInitialCategory_PreselectsAtATime()
    {
        RenderOpen(ReasonCategoryDto.LeftCompany);

        Assert.NotNull(_provider.Find("#user-lock-dialog-lock-at"));
    }

    [Theory]
    [InlineData(ReasonCategoryDto.Other)]
    [InlineData(ReasonCategoryDto.Dismissed)]
    public void Lock_OtherInitialCategory_PreselectsNow(ReasonCategoryDto category)
    {
        RenderOpen(category);

        Assert.Empty(_provider.FindAll("#user-lock-dialog-lock-at"));
    }

    [Fact]
    public void Lock_WhenChoice_ReachesTheDom()
    {
        RenderOpen(ReasonCategoryDto.Other);

        Assert.NotNull(_provider.Find("#user-lock-dialog-when"));
    }

    [Theory]
    [InlineData("2027-01-04 08:02")]
    [InlineData("2027-01-04 07:00")]
    [InlineData("2028-06-01 09:00")]
    [InlineData("tomorrow")]
    public void LockUserDialog_ScheduledInvalidTime_ConfirmDisabled(string lockAt)
    {
        RenderOpen(ReasonCategoryDto.LeftCompany);
        _provider.Find("#user-lock-dialog-reason").Input(LongEnoughReason);

        _provider.Find("#user-lock-dialog-lock-at").Input(lockAt);

        Assert.True(_provider.Find("#user-lock-dialog-confirm").HasAttribute("disabled"));
    }

    [Fact]
    public async Task LockUserDialog_Scheduled_EmitsUtcLockAt()
    {
        RenderOpen(ReasonCategoryDto.LeftCompany);
        _provider.Find("#user-lock-dialog-reason").Input(LongEnoughReason);
        _provider.Find("#user-lock-dialog-lock-at").Input("2027-01-05 09:30");

        await _provider.Find("#user-lock-dialog-confirm").ClickAsync(new MouseEventArgs());

        Assert.NotNull(_confirmed);
        Assert.Equal(new DateTimeOffset(2027, 1, 5, 9, 30, 0, TimeSpan.Zero), _confirmed.LockAt);
        Assert.Equal(ReasonCategoryDto.LeftCompany, _confirmed.Request.Category);
    }

    [Fact]
    public async Task LockUserDialog_Now_EmitsNoLockAt()
    {
        RenderOpen(ReasonCategoryDto.Other);
        _provider.Find("#user-lock-dialog-reason").Input(LongEnoughReason);

        await _provider.Find("#user-lock-dialog-confirm").ClickAsync(new MouseEventArgs());

        Assert.NotNull(_confirmed);
        Assert.Null(_confirmed.LockAt);
    }
}
