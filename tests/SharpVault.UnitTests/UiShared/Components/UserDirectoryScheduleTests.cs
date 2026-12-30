// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Microsoft.AspNetCore.Components.Web;
using MudBlazor;
using NSubstitute;
using SharpVault.Dtos.Users;
using SharpVault.UI.Shared.Components.Users;
using SharpVault.UI.Shared.Components.Vault;
using SharpVault.UI.Shared.Services;
using SharpVault.UnitTests.Support.Theme;

namespace SharpVault.UnitTests.UiShared.Components;

public sealed class UserDirectoryScheduleTests : ShellTestContext
{
    private const string LongEnoughReason = "Withdrawn by the second administrator";
    private const string ScheduledText = "Lock scheduled for";
    private const string ServerRejectedReason = "Left the company for the scheduled handover";

    private IRenderedComponent<MudDialogProvider> _providers = default!;

    private FakeTimeProvider Clock => Services.GetRequiredService<FakeTimeProvider>();

    private UserSummaryDto Pending(DateTimeOffset lockAt) => new()
    {
        UserId = Guid.NewGuid(),
        DisplayName = "User One",
        Email = "user.one@sharpvault.invalid",
        Status = UserStatusDto.Active,
        LastSignInAt = Clock.GetUtcNow(),
        ScheduledLockId = Guid.NewGuid(),
        ScheduledLockAt = lockAt,
    };

    private UserSummaryDto Active(string name) => new()
    {
        UserId = Guid.NewGuid(),
        DisplayName = name,
        Email = $"{name.ToLowerInvariant().Replace(' ', '.')}@sharpvault.invalid",
        Status = UserStatusDto.Active,
        LastSignInAt = Clock.GetUtcNow(),
    };

    private IRenderedComponent<UserDirectoryTable> RenderDirectory(params UserSummaryDto[] users)
    {
        SignInAs("Admin One", isAdmin: true);
        UsersClient.ListUsersAsync(50, null, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(ApiResponse<UserPageDto>.Success(new UserPageDto { Users = [.. users] })));
        _providers = RenderDialogProviders();
        return Render<UserDirectoryTable>();
    }

    private static string Id(Guid value) => value.ToString("D");

    private async Task ConfirmDialogAsync(string prefix, string reason)
    {
        _providers.Find($"#{prefix}-reason").Input(reason);
        await _providers.Find($"#{prefix}-confirm").ClickAsync(new MouseEventArgs());
    }

    [Fact]
    public void UserDirectoryTable_PendingSchedule_ShowsTimeAndCancel()
    {
        var user = Pending(Clock.GetUtcNow().AddDays(1));

        var cut = RenderDirectory(user);

        Assert.Contains(ScheduledText, cut.Find($"#user-lock-scheduled-{Id(user.UserId)}").TextContent, StringComparison.Ordinal);
        Assert.NotNull(cut.Find($"#user-cancel-lock-{Id(user.UserId)}"));
    }

    [Fact]
    public void UserDirectoryTable_ScheduleTimePassed_ShowsNoCancelButton()
    {
        var user = Pending(Clock.GetUtcNow().AddMinutes(-1));

        var cut = RenderDirectory(user);

        Assert.Empty(cut.FindAll($"#user-cancel-lock-{Id(user.UserId)}"));
    }

    [Fact]
    public void UserDirectoryTable_LockedUser_ShowsNoPendingText()
    {
        var user = Pending(Clock.GetUtcNow().AddDays(1));
        user.Status = UserStatusDto.Locked;

        var cut = RenderDirectory(user);

        Assert.Empty(cut.FindAll($"#user-lock-scheduled-{Id(user.UserId)}"));
        Assert.Empty(cut.FindAll($"#user-cancel-lock-{Id(user.UserId)}"));
    }

    [Fact]
    public async Task UserDirectoryTable_CancelConfirmed_CallsCancelWithScheduleId()
    {
        var user = Pending(Clock.GetUtcNow().AddDays(1));
        var scheduleId = user.ScheduledLockId!.Value;
        UsersClient.CancelScheduledLockAsync(user.UserId, scheduleId, Arg.Any<LockUserRequestDto>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(ApiResponse<UserSummaryDto>.Success(Active("User One"))));
        var cut = RenderDirectory(user);

        cut.Find($"#user-cancel-lock-{Id(user.UserId)}").Click();
        await ConfirmDialogAsync("user-cancel-lock-dialog", LongEnoughReason);

        _ = UsersClient.Received(1).CancelScheduledLockAsync(
            user.UserId,
            scheduleId,
            Arg.Is<LockUserRequestDto>(request => request.Reason == LongEnoughReason),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UserDirectoryTable_ScheduledLock_CallsScheduleEndpointNotLock()
    {
        var user = Active("User One");
        var lockAt = Clock.GetUtcNow().AddDays(1);
        UsersClient.ScheduleLockAsync(user.UserId, Arg.Any<ScheduleLockRequestDto>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(ApiResponse<UserSummaryDto>.Success(user)));
        var cut = RenderDirectory(user);

        cut.Find($"#user-lock-{Id(user.UserId)}").Click();
        _providers.Find("#user-lock-dialog-when-scheduled").Click();
        _providers.Find("#user-lock-dialog-lock-at").Input(lockAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
        await ConfirmDialogAsync("user-lock-dialog", LongEnoughReason);

        _ = UsersClient.Received(1).ScheduleLockAsync(
            user.UserId,
            Arg.Is<ScheduleLockRequestDto>(request => request.Reason == LongEnoughReason),
            Arg.Any<CancellationToken>());
        _ = UsersClient.DidNotReceive().LockAsync(user.UserId, Arg.Any<LockUserRequestDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UserDirectoryTable_ScheduleRejected_ShowsErrorAndKeepsRowUnchanged()
    {
        var user = Active("User One");
        var lockAt = Clock.GetUtcNow().AddDays(1);
        UsersClient.ScheduleLockAsync(user.UserId, Arg.Any<ScheduleLockRequestDto>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(ApiResponse<UserSummaryDto>.Failed()));
        var cut = RenderDirectory(user);

        cut.Find($"#user-lock-{Id(user.UserId)}").Click();
        _providers.Find("#user-lock-dialog-when-scheduled").Click();
        _providers.Find("#user-lock-dialog-lock-at").Input(lockAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
        await ConfirmDialogAsync("user-lock-dialog", ServerRejectedReason);

        Assert.Contains(VaultStatusText.FailedText, cut.Find("#admin-users-status").TextContent, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll($"#user-lock-scheduled-{Id(user.UserId)}"));
        Assert.Empty(cut.FindAll($"#user-unlock-{Id(user.UserId)}"));
        Assert.NotNull(cut.Find($"#user-lock-{Id(user.UserId)}"));
    }
}
