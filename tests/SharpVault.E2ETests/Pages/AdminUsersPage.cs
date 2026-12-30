// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using Microsoft.Playwright;
using SharpVault.E2ETests.Support;

namespace SharpVault.E2ETests.Pages;

public sealed class AdminUsersPage(IPage page, string webUrl) : PageObject(page)
{
    private const string TableId = "admin-users-table";
    private const string CountsIdPrefix = "user-counts-";
    private const string CountsSecretsId = "user-counts-secrets";
    private const string CountsSharesId = "user-counts-shares";
    private const string CountsCloseId = "user-counts-close";
    private const string LockIdPrefix = "user-lock-";
    private const string TransferIdPrefix = "user-transfer-";
    private const string ScheduledIdPrefix = "user-lock-scheduled-";
    private const string CancelLockIdPrefix = "user-cancel-lock-";
    private const string LockDialogPrefix = "user-lock-dialog";
    private const string LockCategoryId = LockDialogPrefix + "-category";
    private const string LockReasonId = LockDialogPrefix + "-reason";
    private const string LockConfirmId = LockDialogPrefix + "-confirm";
    private const string LockScheduledOptionId = LockDialogPrefix + "-when-scheduled";
    private const string LockAtId = LockDialogPrefix + "-lock-at";
    private const string CancelDialogPrefix = "user-cancel-lock-dialog";
    private const string CancelReasonId = CancelDialogPrefix + "-reason";
    private const string CancelConfirmId = CancelDialogPrefix + "-confirm";
    private const string LockCategoryOption = "Left the company";
    private const string LockAtFormat = "yyyy-MM-dd HH:mm";
    private const string ScheduledText = "Lock scheduled for";

    public async Task OpenAsync()
    {
        await GoToAsync(webUrl + Routes.AdminUsers);
        await ShowsAsync(TableId);
    }

    public async Task AssertCountsAsync(Guid userId, string secrets, string shares)
    {
        await ClickAsync(CountsIdPrefix + userId.ToString("D"));
        await HasExactTextAsync(CountsSecretsId, secrets);
        await HasExactTextAsync(CountsSharesId, shares);
        await ClickAsync(CountsCloseId);
    }

    public async Task LockAsync(Guid userId, string reason)
    {
        await ClickAsync(LockIdPrefix + userId.ToString("D"));
        await ChooseOptionAsync(LockCategoryId, LockCategoryOption);
        await FillAsync(LockReasonId, reason);
        await ClickAsync(LockConfirmId);
        await HidesAsync(LockConfirmId);
    }

    public async Task ScheduleLockAsync(Guid userId, string reason, DateTimeOffset lockAt)
    {
        await ClickAsync(LockIdPrefix + userId.ToString("D"));
        await ClickAsync(LockScheduledOptionId);
        await FillAsync(LockAtId, lockAt.UtcDateTime.ToString(LockAtFormat, CultureInfo.InvariantCulture));
        await FillAsync(LockReasonId, reason);
        await ClickAsync(LockConfirmId);
        await HidesAsync(LockConfirmId);
    }

    public async Task AssertScheduledLockShownAsync(Guid userId)
    {
        await ContainsTextAsync(ScheduledIdPrefix + userId.ToString("D"), ScheduledText);
    }

    public async Task CancelScheduledLockAsync(Guid userId, string reason)
    {
        await ClickAsync(CancelLockIdPrefix + userId.ToString("D"));
        await FillAsync(CancelReasonId, reason);
        await ClickAsync(CancelConfirmId);
        await HidesAsync(CancelConfirmId);
    }

    public async Task AssertScheduledLockClearedAsync(Guid userId)
    {
        await HidesAsync(ScheduledIdPrefix + userId.ToString("D"));
        await ShowsAsync(LockIdPrefix + userId.ToString("D"));
    }

    public async Task StartTransferAsync(Guid userId)
    {
        await ClickAsync(TransferIdPrefix + userId.ToString("D"));
    }
}
