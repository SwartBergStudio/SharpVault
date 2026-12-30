// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Cryptography;
using SharpVault.Backup;
using SharpVault.Backup.Crypto;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.DataBackup.Factories;
using SharpVault.IntegrationTests.DataBackup.Support;

namespace SharpVault.IntegrationTests.DataBackup;

[Trait("Category", "Security")]
[Collection(nameof(BackupStorageGroup))]
public sealed class BackupLeakageTests(BackupStorageFixture fixture) : BackupStorageTest(fixture)
{
    private const string OutputFolderName = "out";
    private const string MarkedUserPartition = "users";
    private const string MarkedUserRow = "user-marked";
    private const UnixFileMode OwnerOnlyFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode OwnerOnlyDirectory = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    [Fact]
    public async Task BackupFiles_HoldNoPlaintextMarker()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await BackupSeed.SeedMarkersAsync(Storage, cancellationToken);
        var stored = await Storage.GetAsync(TableNames.Users, MarkedUserPartition, MarkedUserRow, cancellationToken);
        Assert.Contains(BackupSeed.Marker, Assert.IsType<string>(stored["Email"]), StringComparison.Ordinal);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);

        var files = Directory.EnumerateFiles(folder).ToList();

        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var bytes = await File.ReadAllBytesAsync(file, cancellationToken);
            Assert.False(bytes.AsSpan().IndexOf(BackupSeed.MarkerBytes) >= 0, Path.GetFileName(file));
        }
    }

    [Fact]
    public async Task Tool_AllOutputAndLogs_HoldNoSeededMarkerKeyOrBackupKey()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await BackupSeed.SeedMarkersAsync(Storage, cancellationToken);
        using var folder = new BackupTempFolder();
        var output = folder.Child(OutputFolderName);
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(BackupKeyText.KeyLength));
        var variables = BackupToolProcess.Variables(Storage.ConnectionString, key, BackupToolProcess.DevelopmentEnvironment);

        var backup = await BackupToolProcess.RunAsync(
            [BackupToolProcess.BackupVerb, BackupToolProcess.OutputOption, output],
            variables,
            BackupToolProcess.DefaultTimeout);
        var verify = await BackupToolProcess.RunAsync(
            [BackupToolProcess.VerifyVerb, BackupToolProcess.InputOption, output],
            variables,
            BackupToolProcess.DefaultTimeout);
        await Storage.ResetAsync(cancellationToken);
        var restore = await BackupToolProcess.RunAsync(
            [BackupToolProcess.RestoreVerb, BackupToolProcess.InputOption, output, BackupToolProcess.ConfirmRollbackOption],
            variables,
            BackupToolProcess.DefaultTimeout);

        Assert.All(new[] { backup, verify, restore }, run => Assert.Equal(BackupExitCodes.Done, run.ExitCode));
        foreach (var run in new[] { backup, verify, restore })
        {
            Assert.DoesNotContain(BackupSeed.Marker, run.Output, StringComparison.Ordinal);
            Assert.DoesNotContain(key, run.Output, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Backup_Files_AreOwnerOnly()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Unix file modes only.");
            return;
        }

        var cancellationToken = TestContext.Current.CancellationToken;
        await BackupSeed.SeedBasicAsync(Storage, cancellationToken);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);

        var files = Directory.EnumerateFiles(folder).ToList();

        Assert.Equal(OwnerOnlyDirectory, File.GetUnixFileMode(folder));
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            Assert.Equal(OwnerOnlyFile, File.GetUnixFileMode(file));
        }
    }
}
