// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Azure.Data.Tables;
using Microsoft.Playwright;
using SharpVault.E2ETests.Hosting;
using SharpVault.E2ETests.Pages;
using SharpVault.E2ETests.Support;

namespace SharpVault.E2ETests.Journeys;

[Collection(nameof(AdminJourneyGroup))]
[Trait("Category", "E2E")]
public sealed class AdminJourneyTests(E2EHost host)
{
    private const string UsernameValue = "user.one@sharpvault.invalid";
    private const string ValuePrefix = "admin-journey-value-";
    private const string TransferFolderPrefix = "Transferred from User One";
    private const string Completed = "Completed";
    private const string LoweredIdleSeconds = "600";
    private const string AlternateIdleSeconds = "660";
    private const string LoweredClipboardSeconds = "20";
    private const string AlternateClipboardSeconds = "25";

    private static readonly Regex TransferDetailUrl = new(@"/admin/transfers/[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\z", RegexOptions.CultureInvariant);
    private const string LockReasonPrefix = "Left the company after the notice period ended in ";
    private const string TransferReasonPrefix = "Transfer of the vault to a colleague after the notice period in ";
    private const string CountOfOneSecret = "1";
    private const string CountOfNoShares = "0";
    private const string AuditLogTable = "AuditLog";
    private const string PartitionFormat = "yyyyMM";
    private const string InvertedTicksFormat = "D19";
    private const string AuditFileNamePrefix = "sharpvault-audit-";
    private const string AuditCsvHeader = "OccurredAtUtc,EventType,";
    private const string SeededEventType = "SecretCreated";
    private const string SeededIpAddress = "198.51.100.23";
    private const string SeededUserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) SharpVault-E2E";
    private const int SeededAuditRows = 800;
    private const int TransactionBatchSize = 100;
    private const int SignalRMessageLimitBytes = 64 * 1024;
    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];

    [Fact]
    public async Task AdminJourney_LockTransferApprove_TargetReceivesAndLockedUserIsRefused()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var loginName = "0 Admin Login " + suffix;
        var valueMarker = ValuePrefix + suffix;

        await using var userOne = await host.OpenSessionAsync();
        var userOnePage = await userOne.NewPageAsync();
        var userOneSignIn = new LocalSignInPage(userOnePage, host.WebUrl);
        await userOneSignIn.OpenAsync();
        await userOneSignIn.SignInAsAsync(E2EAccounts.UserOne);
        var userOneVault = new VaultPage(userOnePage, host.WebUrl);
        await userOneVault.OpenAsync();
        await userOneVault.CreateLoginAsync(loginName, UsernameValue, valueMarker);

        await using var adminOne = await host.OpenSessionAsync();
        var adminOnePage = await adminOne.NewPageAsync();
        var adminOneSignIn = new LocalSignInPage(adminOnePage, host.WebUrl);
        await adminOneSignIn.OpenAsync();
        await adminOneSignIn.SignInAsAsync(E2EAccounts.AdminOne);
        var adminUsers = new AdminUsersPage(adminOnePage, host.WebUrl);
        await adminUsers.OpenAsync();
        await adminUsers.AssertCountsAsync(E2EAccounts.UserOneId, CountOfOneSecret, CountOfNoShares);
        await adminUsers.LockAsync(E2EAccounts.UserOneId, LockReasonPrefix + suffix + ".");

        await using var adminTwo = await host.OpenSessionAsync();
        var adminTwoPage = await adminTwo.NewPageAsync();
        var adminTwoSignIn = new LocalSignInPage(adminTwoPage, host.WebUrl);
        await adminTwoSignIn.OpenAsync();
        await adminTwoSignIn.SignInAsAsync(E2EAccounts.AdminTwo);

        await new ShellPage(userOnePage).OpenVaultAsync();
        await new ShellPage(userOnePage).AssertAccessDeniedAsync();

        await adminUsers.OpenAsync();
        await adminUsers.StartTransferAsync(E2EAccounts.UserOneId);
        var transfers = new TransfersPage(adminOnePage, host.WebUrl);
        await transfers.RequestAsync(E2EAccounts.UserTwo, TransferReasonPrefix + suffix + ".");
        await PageObject.WaitForUrlAsync(adminOnePage, TransferDetailUrl.IsMatch, "a transfer detail URL");
        var transferUrl = adminOnePage.Url;

        await adminTwoPage.GotoAsync(transferUrl);
        var approver = new TransfersPage(adminTwoPage, host.WebUrl);
        await approver.ApproveAsync();
        await approver.AssertStateAsync(Completed);

        await using var userTwo = await host.OpenSessionAsync();
        var userTwoPage = await userTwo.NewPageAsync();
        var userTwoSignIn = new LocalSignInPage(userTwoPage, host.WebUrl);
        await userTwoSignIn.OpenAsync();
        await userTwoSignIn.SignInAsAsync(E2EAccounts.UserTwo);
        var userTwoVault = new VaultPage(userTwoPage, host.WebUrl);
        await userTwoVault.OpenAsync();
        await userTwoVault.OpenFolderAsync(TransferFolderPrefix);
        await userTwoVault.AssertListShowsAsync(loginName);
        await userTwoVault.OpenItemAsync(loginName);
        await new SecretDetailPage(userTwoPage).RevealValueAsync(valueMarker);

        userOne.Errors.AssertClean(userOnePage.Url);
        adminOne.Errors.AssertClean(adminOnePage.Url);
        adminTwo.Errors.AssertClean(adminTwoPage.Url);
        userTwo.Errors.AssertClean(userTwoPage.Url);
    }


    [Fact]
    public async Task AdminAuditExport_SeededLog_DownloadsCsvAboveSignalRLimitAndOwnerSeesActivity()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var loginName = "0 Audit Owner " + suffix;
        await SeedAuditRowsAsync(cancellationToken);
        await using var adminOne = await host.OpenSessionAsync();
        var page = await adminOne.NewPageAsync();
        var signIn = new LocalSignInPage(page, host.WebUrl);
        await signIn.OpenAsync();
        await signIn.SignInAsAsync(E2EAccounts.AdminOne);
        var vault = new VaultPage(page, host.WebUrl);
        await vault.OpenAsync();
        await vault.CreateLoginAsync(loginName, UsernameValue, ValuePrefix + suffix);

        await new ShellPage(page).OpenAdminAuditAsync();
        var audit = new AdminAuditPage(page);
        await audit.WaitForAsync();
        await audit.AssertEntriesShownAsync();
        var download = await audit.ExportAsync();

        Assert.StartsWith(AuditFileNamePrefix, download.SuggestedFilename, StringComparison.Ordinal);
        var bytes = await SaveDownloadAsync(download, cancellationToken);
        Assert.True(bytes.Length > SignalRMessageLimitBytes, $"The export was {bytes.Length} bytes, below the {SignalRMessageLimitBytes}-byte limit it must cross.");
        Assert.True(bytes.AsSpan(0, Utf8Bom.Length).SequenceEqual(Utf8Bom));
        Assert.StartsWith(AuditCsvHeader, Encoding.UTF8.GetString(bytes, Utf8Bom.Length, AuditCsvHeader.Length + 1), StringComparison.Ordinal);

        await vault.OpenAsync();
        await vault.OpenItemAsync(loginName);
        var detail = new SecretDetailPage(page);
        await detail.WaitForAsync();
        await detail.OpenActivityAsync();
        await new SecretActivityPage(page).AssertEntriesShownAsync();
        adminOne.Errors.AssertClean(page.Url);
    }

    [Fact]
    public async Task AdminSettingsJourney_LowerTimeoutsSaveAndAuditRecordsOldAndNewValues()
    {
        await using var adminSession = await host.OpenSessionAsync();
        var adminPage = await adminSession.NewPageAsync();
        var signIn = new LocalSignInPage(adminPage, host.WebUrl);
        await signIn.OpenAsync();
        await signIn.SignInAsAsync(E2EAccounts.AdminOne);
        var settings = new AdminSettingsPage(adminPage);
        await settings.OpenFromNavAsync();
        var oldIdle = await settings.IdleSecondsAsync();
        var oldClipboard = await settings.ClipboardSecondsAsync();
        var newIdle = oldIdle == LoweredIdleSeconds ? AlternateIdleSeconds : LoweredIdleSeconds;
        var newClipboard = oldClipboard == LoweredClipboardSeconds ? AlternateClipboardSeconds : LoweredClipboardSeconds;

        await settings.SetIdleSecondsAsync(newIdle);
        await settings.SetClipboardSecondsAsync(newClipboard);
        await settings.SaveAsync();
        await settings.AssertSavedAsync();
        var reason = $"IdleLockTimeoutSeconds: {oldIdle} -> {newIdle}; ClipboardClearSeconds: {oldClipboard} -> {newClipboard}";

        await settings.OpenAuditFromNavAsync();
        await new AdminAuditPage(adminPage).WaitForAsync();
        await settings.AssertAuditRowAsync(reason);

        await settings.OpenFromNavAsync();
        await settings.SetIdleSecondsAsync(oldIdle);
        await settings.SetClipboardSecondsAsync(oldClipboard);
        await settings.SaveAsync();
        await settings.AssertSavedAsync();

        adminSession.Errors.AssertClean(adminPage.Url);
    }

    private async Task SeedAuditRowsAsync(CancellationToken cancellationToken)
    {
        var table = new TableServiceClient(host.StorageConnectionString).GetTableClient(AuditLogTable);
        var now = DateTimeOffset.UtcNow;
        var partition = now.UtcDateTime.ToString(PartitionFormat, CultureInfo.InvariantCulture);
        var actions = Enumerable.Range(0, SeededAuditRows)
            .Select(index => new TableTransactionAction(TableTransactionActionType.Add, SeededAuditRow(partition, now.AddSeconds(-index), index)))
            .ToList();
        for (var offset = 0; offset < actions.Count; offset += TransactionBatchSize)
        {
            await table.SubmitTransactionAsync(actions.Skip(offset).Take(TransactionBatchSize), cancellationToken);
        }
    }

    private static TableEntity SeededAuditRow(string partition, DateTimeOffset occurredAt, int index) =>
        new(partition, (DateTime.MaxValue.Ticks - occurredAt.UtcTicks).ToString(InvertedTicksFormat, CultureInfo.InvariantCulture) + "_" + Guid.NewGuid().ToString("N"))
        {
            ["EventType"] = SeededEventType,
            ["ActorId"] = E2EAccounts.AdminOneId.ToString("D"),
            ["TargetId"] = Guid.NewGuid().ToString("D"),
            ["OccurredAt"] = occurredAt,
            ["IpAddress"] = SeededIpAddress,
            ["Reason"] = "Seeded for the export size check, entry " + index.ToString(CultureInfo.InvariantCulture),
            ["UserAgent"] = SeededUserAgent,
        };

    private static async Task<byte[]> SaveDownloadAsync(IDownload download, CancellationToken cancellationToken)
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".csv");
        try
        {
            await download.SaveAsAsync(path);
            return await File.ReadAllBytesAsync(path, cancellationToken);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
