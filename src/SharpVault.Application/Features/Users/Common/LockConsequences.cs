// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Features.OneTimeLinks.Common;
using SharpVault.Application.Features.Sharing.Common;
using SharpVault.Domain.Audit;
using SharpVault.Domain.Sharing;
using SharpVault.Domain.Users;

namespace SharpVault.Application.Features.Users.Common;

public sealed class LockConsequences(
    OneTimeLinkRevoker links,
    ShareGrantService shares,
    AdminAuditWriter audit)
{
    public async Task ApplyAsync(
        Guid userId,
        Guid actorId,
        ReasonCategory category,
        string? ipAddress,
        CancellationToken cancellationToken)
    {
        await links.RevokeAllForCreatorAsync(userId, actorId, ipAddress, cancellationToken);

        if (category == ReasonCategory.Dismissed)
        {
            await RevokeReceivedSharesAsync(userId, actorId, ipAddress, cancellationToken);
        }
    }

    private async Task RevokeReceivedSharesAsync(Guid userId, Guid actorId, string? ipAddress, CancellationToken cancellationToken)
    {
        var outcome = await shares.RevokeAllReceivedAsync(
            userId,
            grant => AuditRevokedAsync(grant, actorId, ipAddress),
            cancellationToken);
        if (!outcome.IsComplete)
        {
            throw new InvalidOperationException(UserAdminMessages.ReceivedSharesNotRevoked);
        }
    }

    private Task AuditRevokedAsync(ShareGrant grant, Guid actorId, string? ipAddress) =>
        audit.WriteCommittedAsync(ToRevokedAudit(grant, actorId, ipAddress));

    private static AdminAuditItem ToRevokedAudit(ShareGrant grant, Guid actorId, string? ipAddress)
    {
        var isSecret = grant.ItemKind == ShareItemKind.Secret;
        return new AdminAuditItem(
            isSecret ? AuditEventType.SecretShareRevoked : AuditEventType.FolderShareRevoked,
            actorId,
            OwnerId: grant.OwnerId,
            TargetId: grant.ItemId,
            TransferId: null,
            ReasonCategory: null,
            Reason: null,
            IpAddress: ipAddress,
            SecretId: isSecret ? grant.ItemId : null,
            RecipientId: grant.RecipientId);
    }
}
