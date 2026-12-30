// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Claims;

namespace SharpVault.Web.Security;

public interface ISharedSessionClient
{
    Task<SharedSessionCheck> CheckAsync(ClaimsPrincipal principal, CancellationToken cancellationToken);

    Task<SharedRevokeOutcome> RevokeAsync(ClaimsPrincipal principal, HeldAccessToken held, CancellationToken cancellationToken);
}
