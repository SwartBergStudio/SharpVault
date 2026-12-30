// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure;
using Azure.Data.Tables;
using Mapster;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Domain.Settings;
using SharpVault.Infrastructure.Storage;

namespace SharpVault.Infrastructure.Settings;

public sealed class TableSettingsStore(TableServiceClient tableServiceClient) : ISettingsStore
{
    private const int ConflictStatus = 409;
    private const int PreconditionFailedStatus = 412;
    private const int NotFoundStatus = 404;

    private readonly TableClient _table = tableServiceClient.GetTableClient(TableNames.Settings);

    public async Task<Versioned<OrganisationSettings>?> GetAsync(CancellationToken cancellationToken)
    {
        var response = await _table.GetEntityIfExistsAsync<SettingsTableEntity>(
            SettingsKeys.PartitionKey,
            SettingsKeys.RowKey,
            cancellationToken: cancellationToken);

        if (!response.HasValue || response.Value is null)
        {
            return null;
        }

        return new Versioned<OrganisationSettings>(response.Value.Adapt<OrganisationSettings>(), response.Value.ETag.ToString());
    }

    public async Task<(StoreWriteResult Result, string? ETag)> AddAsync(OrganisationSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        try
        {
            var response = await _table.AddEntityAsync(settings.Adapt<SettingsTableEntity>(), cancellationToken);
            return (StoreWriteResult.Written, response.Headers.ETag?.ToString());
        }
        catch (RequestFailedException exception) when (exception.Status == ConflictStatus)
        {
            return (StoreWriteResult.AlreadyExists, null);
        }
    }

    public async Task<(StoreWriteResult Result, string? ETag)> ReplaceAsync(OrganisationSettings settings, string etag, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentException.ThrowIfNullOrWhiteSpace(etag);

        try
        {
            var response = await _table.UpdateEntityAsync(
                settings.Adapt<SettingsTableEntity>(),
                new ETag(etag),
                TableUpdateMode.Replace,
                cancellationToken);
            return (StoreWriteResult.Written, response.Headers.ETag?.ToString());
        }
        catch (RequestFailedException exception) when (exception.Status == PreconditionFailedStatus)
        {
            return (StoreWriteResult.Conflict, null);
        }
        catch (RequestFailedException exception) when (exception.Status == NotFoundStatus)
        {
            return (StoreWriteResult.NotFound, null);
        }
    }
}
