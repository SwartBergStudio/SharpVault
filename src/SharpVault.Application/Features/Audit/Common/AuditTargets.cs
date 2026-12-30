// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Collections.Frozen;
using SharpVault.Domain.Audit;

namespace SharpVault.Application.Features.Audit.Common;

public static class AuditTargets
{
    private static readonly FrozenSet<AuditEventType> UserTargetEvents =
    [
        AuditEventType.UserLocked,
        AuditEventType.UserUnlocked,
        AuditEventType.TransferRequested,
        AuditEventType.TransferApproved,
        AuditEventType.TransferRejected,
        AuditEventType.TransferExpired,
        AuditEventType.TransferStarted,
        AuditEventType.TransferBlocked,
        AuditEventType.TransferResumed,
        AuditEventType.TransferAborted,
        AuditEventType.TransferReleaseStarted,
        AuditEventType.TransferCompleted,
        AuditEventType.TransferApprovalDenied,
        AuditEventType.AuditLogExported,
        AuditEventType.UserLockScheduled,
        AuditEventType.UserLockScheduleCancelled,
        AuditEventType.ScheduledLockApplied,
        AuditEventType.ScheduledLockFailed,
    ];

    public static bool IsUserTarget(AuditEventType eventType) => UserTargetEvents.Contains(eventType);
}
