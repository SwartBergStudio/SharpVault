// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Cryptography;
using SharpVault.Backup;
using SharpVault.Backup.Crypto;
using SharpVault.Backup.Errors;
using SharpVault.Backup.Files;
using SharpVault.Backup.Format;
using SharpVault.Backup.Verify;
using SharpVault.Infrastructure.Storage;

namespace SharpVault.UnitTests.DataBackup;

[Trait("Category", "Security")]
[Collection(nameof(BackupUnitGroup))]
public sealed class BackupVerifierManifestTests
{
    private const int Sha256HexLength = 64;

    [Theory]
    [InlineData("../x")]
    [InlineData("..\\x")]
    [InlineData("/etc/passwd")]
    [InlineData("C:\\x")]
    [InlineData("a/b")]
    [InlineData("Users-00001.svbk\n")]
    [InlineData("Unknown-00001.svbk")]
    [InlineData("OneTimeLinks-00001.svbk")]
    public void Verify_UnsafeFileName_RefusedBeforeOpeningAnyFile(string fileName)
    {
        using var folder = new BackupTempFolder();
        var masterKey = RandomNumberGenerator.GetBytes(BackupCrypto.KeySize);
        var manifest = SignedManifestFolder.ManifestWithTables(Guid.NewGuid(), table => table.Files.Add(new BackupFileEntry
        {
            Name = fileName,
            Rows = 1,
            Bytes = 100,
            Sha256 = new string('0', Sha256HexLength),
        }));
        SignedManifestFolder.Write(folder.Root, manifest, masterKey);

        var exception = Assert.Throws<BackupRefusedException>(() => BackupVerifier.Verify(folder.Root, masterKey, CancellationToken.None));

        Assert.Equal(BackupMessages.UnsafeFileName, exception.Message);
    }

    [Fact]
    public void Verify_ReparsePointFile_Refused()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Symbolic links are checked on Unix only.");
            return;
        }

        using var folder = new BackupTempFolder();
        var masterKey = RandomNumberGenerator.GetBytes(BackupCrypto.KeySize);
        var target = folder.Child("target.bin");
        File.WriteAllBytes(target, new byte[100]);
        var fileName = BackupPaths.DataFileName(TableNames.Users, 1);
        File.CreateSymbolicLink(folder.Child(fileName), target);
        var manifest = SignedManifestFolder.ManifestWithTables(Guid.NewGuid(), table => table.Files.Add(new BackupFileEntry
        {
            Name = fileName,
            Rows = 1,
            Bytes = 100,
            Sha256 = new string('0', Sha256HexLength),
        }));
        SignedManifestFolder.Write(folder.Root, manifest, masterKey);

        var exception = Assert.Throws<BackupRefusedException>(() => BackupVerifier.Verify(folder.Root, masterKey, CancellationToken.None));

        Assert.Equal(BackupMessages.ReparsePoint, exception.Message);
    }
}
