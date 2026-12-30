// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.UI.Shared.Components.Audit;

public sealed record AuditDateCheck(DateOnly From, DateOnly To, string? FromError, string? ToError)
{
    public bool IsValid => FromError is null && ToError is null;
}
