// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Application.Features.Transfers.Common;

public static class TransferLimits
{
    public const int MaxSelectedFolders = 100;

    public const int InventoryMaxPages = 50;

    public const int ReencryptParallelism = 8;

    public const int MaxStagePasses = 5;

    public const int MaxReleasePasses = 20;

    public const int MaxPublishPasses = 5;

    public const int MaxTransactionActions = 100;

    public const int NoticeListLimit = 20;

    public const int ReadPageSize = 100;

    public const int PublishPageSize = 50;

    public const int GrantPageSize = 200;

    public static readonly TimeSpan BlockedRetryDelay = TimeSpan.FromSeconds(30);

    public static readonly TimeSpan LockPendingRetryDelay = TimeSpan.FromMinutes(5);
}
