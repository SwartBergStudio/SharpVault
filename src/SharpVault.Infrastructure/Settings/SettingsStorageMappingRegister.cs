// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Mapster;
using SharpVault.Domain.Settings;

namespace SharpVault.Infrastructure.Settings;

public sealed class SettingsStorageMappingRegister : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        config.NewConfig<OrganisationSettings, SettingsTableEntity>()
            .Map(d => d.PartitionKey, _ => SettingsKeys.PartitionKey)
            .Map(d => d.RowKey, _ => SettingsKeys.RowKey)
            .Ignore(d => d.ETag)
            .Ignore(d => d.Timestamp!);

        config.NewConfig<SettingsTableEntity, OrganisationSettings>();
    }
}
