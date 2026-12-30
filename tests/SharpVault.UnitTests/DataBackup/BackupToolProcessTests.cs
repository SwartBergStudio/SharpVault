// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Cryptography;
using SharpVault.Backup;
using SharpVault.Backup.Crypto;
using SharpVault.Backup.Format;
using SharpVault.UnitTests.Support;

namespace SharpVault.UnitTests.DataBackup;

[Trait("Category", "Security")]
[Collection(ProcessSpawningTests.Name)]
public sealed class BackupToolProcessTests
{
    private const string AzuriteAccountKey = "Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==";
    private const string AzuriteConnection = "DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;AccountKey=" + AzuriteAccountKey + ";TableEndpoint=http://127.0.0.1:10002/devstoreaccount1;";
    private const string UnreachableConnection = "DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;AccountKey=" + AzuriteAccountKey + ";TableEndpoint=http://127.0.0.1:1/devstoreaccount1;";
    private const int ShortKeyLength = 16;
    private const int MissingKey = -1;

    [Fact]
    public async Task Tool_ProductionWithConnectionString_Refuses()
    {
        using var folder = new BackupTempFolder();
        var output = folder.Child("out");

        var run = await BackupToolProcess.RunAsync(
            [BackupToolProcess.BackupVerb, BackupToolProcess.OutputOption, output],
            BackupToolProcess.Variables(AzuriteConnection, ValidKey(), BackupToolProcess.ProductionEnvironment),
            BackupToolProcess.DefaultTimeout);

        Assert.Equal(BackupExitCodes.Refused, run.ExitCode);
        Assert.Contains(BackupMessages.StorageRefused, run.Output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(output));
    }

    [Theory]
    [InlineData(MissingKey)]
    [InlineData(ShortKeyLength)]
    public async Task Tool_MissingOrShortBackupKey_Refuses(int keyLength)
    {
        using var folder = new BackupTempFolder();
        var key = keyLength == MissingKey ? null : Convert.ToBase64String(RandomNumberGenerator.GetBytes(keyLength));

        var run = await BackupToolProcess.RunAsync(
            [BackupToolProcess.BackupVerb, BackupToolProcess.OutputOption, folder.Child("out")],
            BackupToolProcess.Variables(AzuriteConnection, key, BackupToolProcess.DevelopmentEnvironment),
            BackupToolProcess.DefaultTimeout);

        Assert.Equal(BackupExitCodes.Refused, run.ExitCode);
        Assert.Contains(BackupMessages.KeyInvalid, run.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tool_NoArguments_ExitsOne()
    {
        var run = await BackupToolProcess.RunAsync(
            [],
            BackupToolProcess.Variables(null, null, BackupToolProcess.DevelopmentEnvironment),
            BackupToolProcess.DefaultTimeout);

        Assert.Equal(BackupExitCodes.Usage, run.ExitCode);
        Assert.Contains(BackupMessages.Usage, run.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tool_StorageUnreachable_ExitsThree()
    {
        using var folder = new BackupTempFolder();
        var output = folder.Child("out");

        var run = await BackupToolProcess.RunAsync(
            [BackupToolProcess.BackupVerb, BackupToolProcess.OutputOption, output],
            BackupToolProcess.Variables(UnreachableConnection, ValidKey(), BackupToolProcess.DevelopmentEnvironment),
            BackupToolProcess.DefaultTimeout);

        Assert.Equal(BackupExitCodes.Failed, run.ExitCode);
        Assert.False(File.Exists(Path.Combine(output, BackupFormat.ManifestFileName)));
    }

    private static string ValidKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(BackupKeyText.KeyLength));
}
