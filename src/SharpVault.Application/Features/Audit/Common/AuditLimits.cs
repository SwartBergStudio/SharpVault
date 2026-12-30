// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Application.Features.Audit.Common;

public static class AuditLimits
{
    public const int DefaultPageSize = 50;

    public const int MaxPageSize = 50;

    public const int MaxRangeDays = 92;

    public const int MaxEventTypes = 5;

    public const int SearchStorageCallBudget = 4;

    public const int ExportMaxRows = 5000;

    public const int ExportStorageCallBudget = 25;

    public const int ExportPageSize = 1000;

    public const int NameChunkSize = 14;

    public const int NameLookupParallelism = 4;

    public const int MaxNameLookupIds = 200;

    public const int DirectoryScanMaxPages = 50;

    public const int DirectoryNamePageSize = 1000;

    public static readonly DateOnly EarliestDate = new(2000, 1, 1);

    public static readonly DateOnly LatestDate = new(2099, 12, 31);
}
