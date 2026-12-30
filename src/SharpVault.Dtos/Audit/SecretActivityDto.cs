// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Dtos.Audit;

public sealed class SecretActivityDto
{
    public DateTimeOffset OccurredAt { get; set; }

    public AuditEventTypeDto EventType { get; set; }

    public Guid ActorId { get; set; }

    public string? ActorName { get; set; }

    public Guid? RecipientId { get; set; }

    public string? RecipientName { get; set; }

    public string? SharePermission { get; set; }
}
