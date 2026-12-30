// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Cryptography;
using SharpVault.Backup.Crypto;
using SharpVault.Backup.Errors;
using SharpVault.Backup.Format;
using SharpVault.Backup.Verify;
using SharpVault.IntegrationTests.DataBackup.Factories;
using SharpVault.IntegrationTests.DataBackup.Support;

namespace SharpVault.IntegrationTests.DataBackup;

[Trait("Category", "Security")]
[Collection(nameof(BackupStorageGroup))]
public sealed class BackupVerifyTamperingTests(BackupStorageFixture fixture) : BackupStorageTest(fixture)
{
    private const string SettingsFile = "Settings-00001.svbk";
    private const string SettingsRenamedFile = "Settings-00002.svbk";
    private const string SourceHostField = "\"SourceHost\": \"";
    private const string EditedMarker = "edited-";

    [Fact]
    public async Task Verify_ManifestEdited_FailsHmac()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await BackupSeed.SeedBasicAsync(Storage, cancellationToken);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        var manifest = Path.Combine(folder, BackupFormat.ManifestFileName);
        var text = await File.ReadAllTextAsync(manifest, cancellationToken);
        await File.WriteAllTextAsync(manifest, text.Replace(SourceHostField, SourceHostField + EditedMarker, StringComparison.Ordinal), cancellationToken);

        Assert.Throws<BackupIntegrityException>(() => harness.Verify(folder));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Verify_FileFromAnotherBackupOrRenamed_Fails(bool renamed)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await BackupSeed.SeedBasicAsync(Storage, cancellationToken);
        using var harness = new BackupHarness(Storage);
        var first = await harness.RunBackupAsync(cancellationToken, harness.Child("first"));
        var second = await harness.RunBackupAsync(cancellationToken, harness.Child("second"));
        if (renamed)
        {
            File.Move(Path.Combine(second, SettingsFile), Path.Combine(second, SettingsRenamedFile));
        }
        else
        {
            File.Copy(Path.Combine(first, SettingsFile), Path.Combine(second, SettingsFile), overwrite: true);
        }

        Assert.Throws<BackupIntegrityException>(() => harness.Verify(second));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Verify_FileMissingOrExtra_Fails(bool missing)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await BackupSeed.SeedBasicAsync(Storage, cancellationToken);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        if (missing)
        {
            File.Delete(Path.Combine(folder, SettingsFile));
        }
        else
        {
            File.Copy(Path.Combine(folder, SettingsFile), Path.Combine(folder, SettingsRenamedFile));
        }

        Assert.Throws<BackupIntegrityException>(() => harness.Verify(folder));
    }

    [Fact]
    public async Task Verify_FileByteFlipped_Fails()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await BackupSeed.SeedBasicAsync(Storage, cancellationToken);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        var file = Path.Combine(folder, SettingsFile);
        var bytes = await File.ReadAllBytesAsync(file, cancellationToken);
        bytes[bytes.Length / 2] ^= 0x01;
        await File.WriteAllBytesAsync(file, bytes, cancellationToken);

        Assert.Throws<BackupIntegrityException>(() => harness.Verify(folder));
    }

    [Fact]
    public async Task Verify_FileLargerThanManifestSays_IsRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await BackupSeed.SeedBasicAsync(Storage, cancellationToken);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        await using (var stream = File.Open(Path.Combine(folder, SettingsFile), FileMode.Append, FileAccess.Write))
        {
            await stream.WriteAsync(new byte[1 << 20], cancellationToken);
        }

        Assert.Throws<BackupIntegrityException>(() => harness.Verify(folder));
    }

    [Fact]
    public async Task Verify_WrongKey_FailsWithoutDetail()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await BackupSeed.SeedBasicAsync(Storage, cancellationToken);
        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        var wrongKey = RandomNumberGenerator.GetBytes(BackupKeyText.KeyLength);

        var exception = Assert.Throws<BackupIntegrityException>(() => BackupVerifier.Verify(folder, wrongKey, CancellationToken.None));

        Assert.DoesNotContain(folder, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SettingsFile, exception.Message, StringComparison.Ordinal);
    }
}
