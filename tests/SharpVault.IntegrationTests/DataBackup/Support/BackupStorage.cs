// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure;
using Azure.Data.Tables;
using SharpVault.Infrastructure.Storage;

namespace SharpVault.IntegrationTests.DataBackup.Support;

public sealed class BackupStorage(string connectionString)
{
    private const int TransactionSize = 100;

    private readonly TableServiceClient _service = new(connectionString);

    public string ConnectionString { get; } = connectionString;

    public TableClient Table(string name) => _service.GetTableClient(name);

    public async Task ResetAsync(CancellationToken cancellationToken)
    {
        await foreach (var table in _service.QueryAsync(cancellationToken: cancellationToken))
        {
            await _service.DeleteTableAsync(table.Name, cancellationToken);
        }

        foreach (var name in TableNames.All)
        {
            await _service.CreateTableIfNotExistsAsync(name, cancellationToken);
        }
    }

    public async Task AddAsync(string table, TableEntity entity, CancellationToken cancellationToken) =>
        await Table(table).AddEntityAsync(entity, cancellationToken);

    public async Task UpsertAsync(string table, TableEntity entity, CancellationToken cancellationToken) =>
        await Table(table).UpsertEntityAsync(entity, TableUpdateMode.Replace, cancellationToken);

    public async Task DeleteAsync(string table, string partitionKey, string rowKey, CancellationToken cancellationToken) =>
        await Table(table).DeleteEntityAsync(partitionKey, rowKey, cancellationToken: cancellationToken);

    public async Task AddManyAsync(string table, IEnumerable<TableEntity> entities, CancellationToken cancellationToken)
    {
        foreach (var batch in entities.GroupBy(entity => entity.PartitionKey, StringComparer.Ordinal).SelectMany(group => group.Chunk(TransactionSize)))
        {
            await Table(table).SubmitTransactionAsync(
                batch.Select(entity => new TableTransactionAction(TableTransactionActionType.Add, entity)),
                cancellationToken);
        }
    }

    public async Task<TableEntity> GetAsync(string table, string partitionKey, string rowKey, CancellationToken cancellationToken)
    {
        var response = await Table(table).GetEntityAsync<TableEntity>(partitionKey, rowKey, cancellationToken: cancellationToken);
        return response.Value;
    }
}
