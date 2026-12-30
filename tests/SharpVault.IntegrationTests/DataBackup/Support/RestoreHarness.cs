// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Core.Pipeline;
using Azure.Data.Tables;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SharpVault.Backup.Restore;
using SharpVault.Backup.Verify;
using SharpVault.Infrastructure.Storage;

namespace SharpVault.IntegrationTests.DataBackup.Support;

public sealed class RestoreHarness : IDisposable
{
    private const string BatchPath = "$batch";
    private const string ConnectionStringsPrefix = "ConnectionStrings:";

    private readonly IHost _host;

    public RestoreHarness(BackupStorage storage, HttpPipelineTransport? transport = null)
    {
        Probe = new BackupProbe();
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = Environments.Development });
        builder.Configuration[ConnectionStringsPrefix + TableStorageConnection.Name] = storage.ConnectionString;
        builder.Services.AddSingleton<HttpPipelinePolicy>(Probe);
        if (transport is not null)
        {
            builder.Services.AddSingleton<HttpPipelineTransport>(transport);
        }

        builder.AddSharpVaultTableServiceClient();
        _host = builder.Build();
        Service = _host.Services.GetRequiredService<TableServiceClient>();
    }

    public BackupProbe Probe { get; }

    public TableServiceClient Service { get; }

    public int Batches => Probe.Requests.Count(request => request.Method == HttpMethod.Post.Method && request.Table == BatchPath);

    public Task RunAsync(string folder, byte[] masterKey, CancellationToken cancellationToken, bool confirmRollback = true) =>
        new RestoreCommand(Service).RunAsync(folder, masterKey, confirmRollback, cancellationToken);

    public static async Task FlipLastByteAsync(string path, CancellationToken cancellationToken)
    {
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken);
        bytes[^1] ^= 0x01;
        await File.WriteAllBytesAsync(path, bytes, cancellationToken);
    }

    public static string DataFilePath(string folder, VerifiedBackup verified, string table) =>
        Path.Combine(folder, verified.Manifest.Tables.Single(entry => entry.Name == table).Files.Single().Name);

    public void Dispose() => _host.Dispose();
}
