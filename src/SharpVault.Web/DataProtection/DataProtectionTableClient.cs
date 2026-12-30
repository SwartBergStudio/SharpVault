// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Data.Tables;
using Azure.Identity;

namespace SharpVault.Web.DataProtection;

public sealed class DataProtectionTableClient(TableClient client)
{
    public TableClient Client { get; } = client;

    public static DataProtectionTableClient Create(Uri serviceUri)
    {
        ArgumentNullException.ThrowIfNull(serviceUri);

        return new DataProtectionTableClient(new TableClient(serviceUri, WebDataProtectionSettings.TableName, new DefaultAzureCredential()));
    }
}
