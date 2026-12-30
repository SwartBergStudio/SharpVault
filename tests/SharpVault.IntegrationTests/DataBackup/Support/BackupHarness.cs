// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Cryptography;
using Azure.Core;
using Azure.Data.Tables;
using SharpVault.Backup;
using SharpVault.Backup.Export;
using SharpVault.Backup.Crypto;
using SharpVault.Backup.Files;
using SharpVault.Backup.Verify;

namespace SharpVault.IntegrationTests.DataBackup.Support;

public sealed class BackupHarness : IDisposable
{
    private const string BackupFolderName = "backup";

    private readonly BackupTempFolder _folder = new();

    public BackupHarness(BackupStorage storage)
    {
        Probe = new BackupProbe();
        var options = new TableClientOptions();
        options.AddPolicy(Probe, HttpPipelinePosition.PerCall);
        Service = new TableServiceClient(storage.ConnectionString, options);
    }

    public BackupProbe Probe { get; }

    public TableServiceClient Service { get; }

    public byte[] MasterKey { get; } = RandomNumberGenerator.GetBytes(BackupKeyText.KeyLength);

    public string OutputPath => _folder.Child(BackupFolderName);

    public string Child(string name) => _folder.Child(name);

    public async Task<string> RunBackupAsync(CancellationToken cancellationToken, string? path = null)
    {
        var folder = BackupPaths.PrepareOutputDirectory(path ?? OutputPath);
        await new BackupCommand(Service).RunAsync(folder, MasterKey, cancellationToken);
        return folder;
    }

    public VerifiedBackup Verify(string folder) => BackupVerifier.Verify(folder, MasterKey, CancellationToken.None);

    public static IReadOnlyList<TableEntity> ReadTable(VerifiedBackup backup, string tableName) =>
        [.. backup.Manifest.Tables.Single(table => table.Name == tableName).Files.SelectMany(backup.ReadRows)];

    public void Dispose() => _folder.Dispose();
}
