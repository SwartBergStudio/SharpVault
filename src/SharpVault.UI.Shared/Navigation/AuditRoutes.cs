// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.UI.Shared.Navigation;

public static class AuditRoutes
{
    public const string AdminAudit = "/admin/audit";
    public const string UserParameter = "userId";

    public static string ForUser(Guid userId) => $"{AdminAudit}?{UserParameter}={userId:D}";
}
