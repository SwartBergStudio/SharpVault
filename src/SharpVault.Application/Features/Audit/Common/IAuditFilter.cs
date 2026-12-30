// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Application.Features.Audit.Common;

public interface IAuditFilter
{
    string? FromDate { get; }

    string? ToDate { get; }

    string? UserId { get; }

    string? EventTypes { get; }
}
