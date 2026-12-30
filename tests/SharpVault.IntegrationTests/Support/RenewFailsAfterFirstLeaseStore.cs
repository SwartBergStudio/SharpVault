// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Domain.Maintenance;

namespace SharpVault.IntegrationTests.Support;

public sealed class RenewFailsAfterFirstLeaseStore(IMaintenanceLeaseStore inner) : IMaintenanceLeaseStore
{
    private int _renewals;

    public Task<Versioned<MaintenanceLease>?> GetAsync(string name, CancellationToken cancellationToken) =>
        inner.GetAsync(name, cancellationToken);

    public Task<Versioned<MaintenanceLease>?> TryAcquireAsync(string name, string holder, TimeSpan duration, CancellationToken cancellationToken) =>
        inner.TryAcquireAsync(name, holder, duration, cancellationToken);

    public async Task<Versioned<MaintenanceLease>?> RenewAsync(MaintenanceLease lease, string etag, TimeSpan duration, CancellationToken cancellationToken)
    {
        if (Interlocked.Increment(ref _renewals) > 1)
        {
            return null;
        }

        return await inner.RenewAsync(lease, etag, duration, cancellationToken);
    }

    public Task ReleaseAsync(MaintenanceLease lease, string etag, CancellationToken cancellationToken) =>
        inner.ReleaseAsync(lease, etag, cancellationToken);
}
