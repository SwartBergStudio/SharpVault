// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Domain.Audit;
using SharpVault.Dtos.Audit;

namespace SharpVault.Application.Features.Audit.Common;

public static class AuditEntryDtoFactory
{
    public static AuditEntryDto ToAdminDto(AuditEntry entry, IReadOnlyDictionary<Guid, string> names)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(names);

        return new AuditEntryDto
        {
            OccurredAt = entry.OccurredAt,
            EventType = ToEventTypeDto(entry.EventType),
            ActorId = entry.ActorId,
            ActorName = NameOf(names, entry.ActorId),
            TargetId = entry.TargetId,
            TargetName = TargetNameOf(entry, names),
            OwnerId = entry.OwnerId,
            OwnerName = NameOf(names, entry.OwnerId),
            SecretId = entry.SecretId,
            RecipientId = entry.RecipientId,
            RecipientName = NameOf(names, entry.RecipientId),
            SharePermission = entry.SharePermission,
            TransferId = entry.TransferId,
            ReasonCategory = entry.ReasonCategory,
            Reason = entry.Reason,
            IpAddress = entry.IpAddress,
            UserAgent = entry.UserAgent,
        };
    }

    public static SecretActivityDto ToSecretActivityDto(AuditEntry entry, IReadOnlyDictionary<Guid, string> names)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(names);

        return new SecretActivityDto
        {
            OccurredAt = entry.OccurredAt,
            EventType = ToEventTypeDto(entry.EventType),
            ActorId = entry.ActorId,
            ActorName = NameOf(names, entry.ActorId),
            RecipientId = entry.RecipientId,
            RecipientName = NameOf(names, entry.RecipientId),
            SharePermission = entry.SharePermission,
        };
    }

    private static AuditEventTypeDto ToEventTypeDto(AuditEventType eventType) => (AuditEventTypeDto)(int)eventType;

    private static string? TargetNameOf(AuditEntry entry, IReadOnlyDictionary<Guid, string> names)
    {
        if (!AuditTargets.IsUserTarget(entry.EventType) || !Guid.TryParse(entry.TargetId, out var targetId))
        {
            return null;
        }

        return NameOf(names, targetId);
    }

    private static string? NameOf(IReadOnlyDictionary<Guid, string> names, Guid? id) =>
        id is { } value && names.TryGetValue(value, out var name) ? name : null;
}
