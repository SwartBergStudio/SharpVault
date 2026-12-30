// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Api.RateLimiting;

public static class RevealLimitEndpointExtensions
{
    public static RouteHandlerBuilder RequireRevealLimits(this RouteHandlerBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder
            .RequireRateLimiting(RateLimitPolicies.Reveal)
            .AddEndpointFilter<SharedRevealLimitFilter>();
    }
}
