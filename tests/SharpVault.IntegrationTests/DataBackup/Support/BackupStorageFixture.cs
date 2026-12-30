// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.IntegrationTests.Factories;
using Testcontainers.Azurite;

namespace SharpVault.IntegrationTests.DataBackup.Support;

public sealed class BackupStorageFixture : IAsyncLifetime
{
    private readonly AzuriteContainer _azurite = new AzuriteBuilder(TestContainerImages.Azurite)
        .WithInMemoryPersistence()
        .Build();

    private BackupStorage? _storage;

    public BackupStorage Storage => _storage ?? throw new InvalidOperationException("The backup storage fixture has not been initialised.");

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await _azurite.StartAsync(cancellationToken);
        _storage = new BackupStorage(_azurite.GetConnectionString());
        await _storage.ResetAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync() => await _azurite.DisposeAsync();
}
