// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Data.Tables;
using SharpVault.Application.Features.Transfers.Common;
using SharpVault.Domain.Transfers;
using SharpVault.Infrastructure.Transfers;

namespace SharpVault.Backup.Export;

public sealed class TransferQuiescence(TableClient transferJobs)
{
    private const string StateColumn = "State";
    private const string CleanupPendingColumn = "CleanupPending";

    private static readonly string[] JobColumns = ["RowKey", StateColumn, CleanupPendingColumn];

    public async Task<IReadOnlyList<TransferJobStatus>> CaptureAsync(CancellationToken cancellationToken)
    {
        var filter = TableClient.CreateQueryFilter(
            $"PartitionKey eq {TransferKeys.TransferPartition} and RowKey ge {TransferKeys.JobPrefix} and RowKey lt {TransferKeys.JobRangeUpperBound}");
        var statuses = new List<TransferJobStatus>();

        await foreach (var row in transferJobs.QueryAsync<TableEntity>(filter, select: JobColumns, cancellationToken: cancellationToken))
        {
            statuses.Add(new TransferJobStatus(
                row.RowKey,
                row.GetString(StateColumn) ?? string.Empty,
                row.GetBoolean(CleanupPendingColumn) ?? false));
        }

        return statuses;
    }

    public static bool AllQuiet(IEnumerable<TransferJobStatus> statuses) => statuses.All(IsQuiet);

    private static bool IsQuiet(TransferJobStatus status)
    {
        if (!Enum.TryParse(status.State, ignoreCase: false, out TransferState state) || !Enum.IsDefined(state))
        {
            return false;
        }

        return state == TransferState.PendingApproval
            || (TransferRules.IsFinal(state) && !status.CleanupPending);
    }
}
