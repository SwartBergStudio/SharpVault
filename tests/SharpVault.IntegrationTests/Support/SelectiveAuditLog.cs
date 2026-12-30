// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Domain.Audit;

namespace SharpVault.IntegrationTests.Support;

public sealed class SelectiveAuditLog(IAuditLog inner) : IAuditLog
{
    private const int ServiceUnavailable = 503;

    public Func<AuditEntry, bool> ShouldFail { get; set; } = _ => false;

    public Task AppendAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        if (ShouldFail(entry))
        {
            throw new RequestFailedException(ServiceUnavailable, "The audit log is unavailable.");
        }

        return inner.AppendAsync(entry, cancellationToken);
    }
}
