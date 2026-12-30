// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Claims;

namespace SharpVault.Web.Security;

internal sealed class PendingSharedRevocation(ClaimsPrincipal principal, HeldAccessToken held, DateTimeOffset expiresAt, DateTimeOffset firstAttemptAt)
{
    public ClaimsPrincipal Principal { get; } = principal;

    public HeldAccessToken Held { get; } = held;

    public DateTimeOffset ExpiresAt { get; } = expiresAt;

    public int Attempts { get; set; }

    public DateTimeOffset NextAttemptAt { get; set; } = firstAttemptAt;
}
