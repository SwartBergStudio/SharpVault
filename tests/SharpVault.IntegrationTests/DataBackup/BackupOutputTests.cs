// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using SharpVault.Backup;
using SharpVault.Backup.Errors;
using SharpVault.Backup.Files;
using SharpVault.Backup.Format;
using SharpVault.Backup.Verify;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.DataBackup.Factories;
using SharpVault.IntegrationTests.DataBackup.Support;

namespace SharpVault.IntegrationTests.DataBackup;

[Trait("Category", "Security")]
[Collection(nameof(BackupStorageGroup))]
public sealed class BackupOutputTests(BackupStorageFixture fixture) : BackupStorageTest(fixture)
{
    private const string KeyIdPartition = "keys";
    private const string KeyIdPrefix = "key-";
    private const string ExistingFile = "existing.txt";
    private const string ExistingContent = "existing";
    private const string OverLimitRowPrefix = "k";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Backup_OutputDirectoryNotEmpty_Refuses(bool isFile)
    {
        using var folder = new BackupTempFolder();
        var output = folder.Child("out");
        if (isFile)
        {
            File.WriteAllText(output, ExistingContent);
        }
        else
        {
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, ExistingFile), ExistingContent);
        }

        var exception = Assert.Throws<BackupRefusedException>(() => BackupPaths.RequireNewOrEmptyOutput(output));

        Assert.Equal(BackupMessages.OutputNotEmpty, exception.Message);
    }

    [Fact]
    public async Task Backup_CancelledMidway_LeavesNoManifest()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await BackupSeed.SeedBasicAsync(Storage, cancellationToken);
        using var harness = new BackupHarness(Storage);
        using var cancellation = new CancellationTokenSource();
        harness.Probe.OnRequest(request =>
        {
            if (request.IsQuery && request.Table == TableNames.Settings)
            {
                cancellation.Cancel();
            }

            return Task.CompletedTask;
        });

        var exception = await Assert.ThrowsAsync<BackupIncompleteException>(() => harness.RunBackupAsync(cancellation.Token));

        Assert.IsAssignableFrom<OperationCanceledException>(exception.InnerException);
        Assert.False(File.Exists(Path.Combine(harness.OutputPath, BackupFormat.ManifestFileName)));
        Assert.False(File.Exists(Path.Combine(harness.OutputPath, BackupFormat.SignatureFileName)));
    }

    [Fact]
    public async Task Backup_KeyIdCountAtLimit_Succeeds()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedKeyIdsAsync(BackupFormat.MaxKeyIds, cancellationToken);
        using var harness = new BackupHarness(Storage);

        var folder = await harness.RunBackupAsync(cancellationToken);
        using var backup = harness.Verify(folder);

        Assert.Equal(BackupFormat.MaxKeyIds, backup.Manifest.KeyIds.Count);
    }

    [Fact]
    public async Task Backup_KeyIdCountAboveLimit_Fails()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedKeyIdsAsync(BackupFormat.MaxKeyIds + 1, cancellationToken);
        using var harness = new BackupHarness(Storage);

        var exception = await Assert.ThrowsAsync<BackupIncompleteException>(() => harness.RunBackupAsync(cancellationToken));

        Assert.Equal(BackupMessages.TooManyKeyIds, Assert.IsType<BackupFailedException>(exception.InnerException).Message);
    }

    [Fact]
    public async Task Backup_NeverReadsOneTimeLinks()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await BackupSeed.SeedBasicAsync(Storage, cancellationToken);
        await Storage.AddAsync(TableNames.OneTimeLinks, BackupSeed.Row("links", "link-1"), cancellationToken);
        await Storage.AddAsync(TableNames.DataProtectionKeys, BackupSeed.Row("keys", "key-ring-1"), cancellationToken);
        await Storage.AddAsync(TableNames.Maintenance, BackupSeed.Row("restore", "current"), cancellationToken);
        await Storage.AddAsync(TableNames.RevealCounters, BackupSeed.Row("reveal", "counter-1"), cancellationToken);
        using var harness = new BackupHarness(Storage);

        var folder = await harness.RunBackupAsync(cancellationToken);
        using var backup = harness.Verify(folder);

        Assert.DoesNotContain(harness.Probe.Requests, request => TablePlan.ExcludedTables.Contains(request.Table));
        Assert.DoesNotContain(backup.Manifest.Tables, table => TablePlan.ExcludedTables.Contains(table.Name));
    }

    [Fact]
    public async Task Verify_PrintsTheDistinctKeyIds()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await Storage.AddManyAsync(
            TableNames.Settings,
            [BackupSeed.Row(KeyIdPartition, "one", KeyIdPrefix + "b"), BackupSeed.Row(KeyIdPartition, "two", KeyIdPrefix + "a"), BackupSeed.Row(KeyIdPartition, "three", KeyIdPrefix + "a"), BackupSeed.Row(KeyIdPartition, "four")],
            cancellationToken);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);

        var output = CaptureVerifyOutput(folder, harness.MasterKey);

        Assert.Contains("Data key ids: key-a, key-b.", output, StringComparison.Ordinal);
    }

    private async Task SeedKeyIdsAsync(int count, CancellationToken cancellationToken) =>
        await Storage.AddManyAsync(
            TableNames.Settings,
            Enumerable.Range(1, count).Select(number => BackupSeed.Row(KeyIdPartition, OverLimitRowPrefix + number.ToString("D5", CultureInfo.InvariantCulture), KeyIdPrefix + number.ToString("D5", CultureInfo.InvariantCulture))),
            cancellationToken);

    private static string CaptureVerifyOutput(string folder, byte[] masterKey)
    {
        var original = Console.Out;
        using var writer = new StringWriter();
        try
        {
            Console.SetOut(writer);
            VerifyCommand.Run(folder, masterKey, CancellationToken.None);
        }
        finally
        {
            Console.SetOut(original);
        }

        return writer.ToString();
    }
}
