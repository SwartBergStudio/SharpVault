// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Common.Models;
using SharpVault.Domain.Settings;

namespace SharpVault.Application.Common.Interfaces;

public interface ISettingsStore
{
    Task<Versioned<OrganisationSettings>?> GetAsync(CancellationToken cancellationToken);

    Task<(StoreWriteResult Result, string? ETag)> AddAsync(OrganisationSettings settings, CancellationToken cancellationToken);

    Task<(StoreWriteResult Result, string? ETag)> ReplaceAsync(OrganisationSettings settings, string etag, CancellationToken cancellationToken);
}
