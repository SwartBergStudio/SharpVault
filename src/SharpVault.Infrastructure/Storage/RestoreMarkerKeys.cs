// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Infrastructure.Storage;

public static class RestoreMarkerKeys
{
    public const string PartitionKey = "restore";

    public const string RowKey = "current";
}
