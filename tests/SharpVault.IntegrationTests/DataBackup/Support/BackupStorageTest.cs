// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.IntegrationTests.DataBackup.Support;

public abstract class BackupStorageTest(BackupStorageFixture fixture) : IAsyncLifetime
{
    protected BackupStorage Storage => fixture.Storage;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await Storage.ResetAsync(CancellationToken.None);
        GC.SuppressFinalize(this);
    }
}
