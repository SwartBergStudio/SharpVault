// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;

namespace SharpVault.IntegrationTests.Support;

public sealed class ThrowingRevealQuotaStore : IRevealQuotaStore
{
    private const int ServiceUnavailable = 503;
    private const string Message = "storage secret detail";

    public Task<RevealQuotaDecision> TryConsumeAsync(Guid userId, DateTimeOffset now, int limit, CancellationToken cancellationToken) =>
        throw new RequestFailedException(ServiceUnavailable, Message);

    public Task<int> PurgeExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        throw new RequestFailedException(ServiceUnavailable, Message);
}
