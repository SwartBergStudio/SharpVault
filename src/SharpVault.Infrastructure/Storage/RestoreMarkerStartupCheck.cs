// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Data.Tables;
using Microsoft.Extensions.Hosting;

namespace SharpVault.Infrastructure.Storage;

public sealed class RestoreMarkerStartupCheck(TableServiceClient tableServiceClient) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var maintenance = tableServiceClient.GetTableClient(TableNames.Maintenance);
        var marker = await maintenance.GetEntityIfExistsAsync<RestoreMarkerTableEntity>(
            RestoreMarkerKeys.PartitionKey,
            RestoreMarkerKeys.RowKey,
            cancellationToken: cancellationToken);

        if (marker.HasValue && marker.Value is { CompletedAt: null })
        {
            throw new InvalidOperationException(TableStorageMessages.RestoreIncomplete);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
