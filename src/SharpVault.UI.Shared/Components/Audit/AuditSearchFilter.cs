// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.UI.Shared.Components.Audit;

public sealed record AuditSearchFilter(DateOnly From, DateOnly To, Guid? UserId, string? EventType);
