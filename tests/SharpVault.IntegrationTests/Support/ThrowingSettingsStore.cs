// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Domain.Settings;

namespace SharpVault.IntegrationTests.Support;

public sealed class ThrowingSettingsStore : ISettingsStore
{
    private const int ServiceUnavailable = 503;
    private const string Message = "Service unavailable";

    public Task<Versioned<OrganisationSettings>?> GetAsync(CancellationToken cancellationToken) =>
        throw new RequestFailedException(ServiceUnavailable, Message);

    public Task<(StoreWriteResult Result, string? ETag)> AddAsync(OrganisationSettings settings, CancellationToken cancellationToken) =>
        throw new RequestFailedException(ServiceUnavailable, Message);

    public Task<(StoreWriteResult Result, string? ETag)> ReplaceAsync(OrganisationSettings settings, string etag, CancellationToken cancellationToken) =>
        throw new RequestFailedException(ServiceUnavailable, Message);
}
