// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Common.Models;

namespace SharpVault.Application.Common.Interfaces;

public interface IRevealQuotaStore
{
    Task<RevealQuotaDecision> TryConsumeAsync(Guid userId, DateTimeOffset now, int limit, CancellationToken cancellationToken);

    Task<int> PurgeExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
