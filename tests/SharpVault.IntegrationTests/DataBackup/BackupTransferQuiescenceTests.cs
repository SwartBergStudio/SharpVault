// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using SharpVault.Backup;
using SharpVault.Backup.Errors;
using SharpVault.Backup.Format;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.DataBackup.Factories;
using SharpVault.IntegrationTests.DataBackup.Support;

namespace SharpVault.IntegrationTests.DataBackup;

[Trait("Category", "Security")]
[Collection(nameof(BackupStorageGroup))]
public sealed class BackupTransferQuiescenceTests(BackupStorageFixture fixture) : BackupStorageTest(fixture)
{
    private const string Approved = "Approved";
    private const string Staging = "Staging";
    private const string PendingApproval = "PendingApproval";
    private const string Completed = "Completed";
    private const int SecondTransferRead = 2;

    private static readonly Guid JobId = Guid.Parse("2b1f6d0e-4c8a-4f5e-9a3b-7d6c5e4f3a21");

    [Fact]
    public async Task Backup_QuietTransfersAtStartAndEnd_Completes()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await Storage.AddAsync(TableNames.TransferJobs, BackupSeed.Job(JobId, PendingApproval), cancellationToken);
        using var harness = new BackupHarness(Storage);

        var folder = await harness.RunBackupAsync(cancellationToken);

        Assert.True(File.Exists(Path.Combine(folder, BackupFormat.ManifestFileName)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Backup_TransferActiveAtStartOrEnd_Fails(bool activeAtStart)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await Storage.AddAsync(TableNames.TransferJobs, BackupSeed.Job(JobId, activeAtStart ? Approved : PendingApproval), cancellationToken);
        using var harness = new BackupHarness(Storage);
        harness.Probe.OnRequest(async request =>
        {
            if (!activeAtStart && IsSecondTransferRead(harness, request))
            {
                await Storage.UpsertAsync(TableNames.TransferJobs, BackupSeed.Job(JobId, Staging), cancellationToken);
            }
        });

        var exception = await Assert.ThrowsAsync<BackupIncompleteException>(() => harness.RunBackupAsync(cancellationToken));

        Assert.Equal(BackupMessages.TransferActive, Assert.IsType<BackupFailedException>(exception.InnerException).Message);
        Assert.False(File.Exists(Path.Combine(harness.OutputPath, BackupFormat.ManifestFileName)));
        if (activeAtStart)
        {
            Assert.All(harness.Probe.Requests.Where(request => request.IsQuery), request => Assert.Equal(TableNames.TransferJobs, request.Table));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Backup_TransferStateChangedDuringBackup_Fails(bool startsAndCompletesMidway)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        if (!startsAndCompletesMidway)
        {
            await Storage.AddAsync(TableNames.TransferJobs, BackupSeed.Job(JobId, PendingApproval), cancellationToken);
        }

        using var harness = new BackupHarness(Storage);
        var midwayJobWritten = false;
        harness.Probe.OnRequest(async request =>
        {
            if (startsAndCompletesMidway && !midwayJobWritten && request.IsQuery && request.Table == TableNames.Settings)
            {
                midwayJobWritten = true;
                await Storage.AddAsync(TableNames.TransferJobs, BackupSeed.Job(JobId, Completed), cancellationToken);
            }

            if (!startsAndCompletesMidway && IsSecondTransferRead(harness, request))
            {
                await Storage.UpsertAsync(TableNames.TransferJobs, BackupSeed.Job(JobId, Completed), cancellationToken);
            }
        });

        var exception = await Assert.ThrowsAsync<BackupIncompleteException>(() => harness.RunBackupAsync(cancellationToken));

        Assert.Equal(BackupMessages.TransferChanged, Assert.IsType<BackupFailedException>(exception.InnerException).Message);
    }

    private static bool IsSecondTransferRead(BackupHarness harness, BackupRequest request) =>
        request.IsQuery
        && request.Table == TableNames.TransferJobs
        && harness.Probe.Requests.Count(item => item.IsQuery && item.Table == TableNames.TransferJobs) == SecondTransferRead;
}
