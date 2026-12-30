// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure;
using Azure.Data.Tables;
using Azure.Data.Tables.Models;
using Mapster;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Domain.Audit;
using SharpVault.Infrastructure.Storage;

namespace SharpVault.Infrastructure.Audit;

public sealed class TableAuditLog(TableServiceClient tableServiceClient) : IAuditLog
{
    private readonly TableClient _table = tableServiceClient.GetTableClient(TableNames.AuditLog);
    private readonly TableClient _secretIndex = tableServiceClient.GetTableClient(TableNames.SecretAuditLog);

    public async Task AppendAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);

        await AddOnceAsync(_table, entry.Adapt<AuditLogTableEntity>(), cancellationToken);

        if (entry.OwnerId is not null && entry.SecretId is not null)
        {
            await AddOnceAsync(_secretIndex, entry.Adapt<SecretAuditLogTableEntity>(), cancellationToken);
        }
    }

    private static async Task AddOnceAsync<TEntity>(TableClient table, TEntity entity, CancellationToken cancellationToken)
        where TEntity : ITableEntity
    {
        var attempt = new WriteAttempt();
        try
        {
            using var scope = attempt.Track();
            await table.AddEntityAsync(entity, cancellationToken);
        }
        catch (RequestFailedException exception) when (attempt.WasResent && exception.ErrorCode == TableErrorCode.EntityAlreadyExists)
        {
        }
    }
}
