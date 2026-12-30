// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.ServiceDefaults.Hosting;

public static class ProductionHostingMessages
{
    public const string AllowedHostsRequired = "AllowedHosts is required outside the Development environment. List the host names this instance serves, separated by semicolons.";

    public const string AllowedHostsWildcard = "AllowedHosts must not contain a wildcard outside the Development environment. List each host name explicitly.";

    public const string ForwardedHeadersFlagNotAllowed = "FORWARDEDHEADERS_ENABLED is not allowed outside the Development environment. Set ForwardedHeaders:Enabled with KnownProxies or KnownNetworks instead.";

    public const string ForwardedHeadersUnreadable = "The ForwardedHeaders settings could not be read. Enabled must be true or false, and ForwardLimit must be a whole number.";

    public const string ForwardedHeadersEnabledRequired = "ForwardedHeaders:Enabled must be set to true or false outside the Development environment.";

    public const string ForwardedHeadersProxiesRequired = "ForwardedHeaders:KnownProxies or ForwardedHeaders:KnownNetworks must list at least one address when ForwardedHeaders:Enabled is true.";

    public const string ForwardedHeadersEntryInvalid = "ForwardedHeaders:KnownProxies and ForwardedHeaders:KnownNetworks must contain only IP addresses or CIDR networks, with no empty entries.";

    public const string ForwardedHeadersTrustsAll = "ForwardedHeaders must not trust every address. Remove 0.0.0.0, ::, and any network with prefix length 0.";

    public const string ForwardLimitOutOfRange = "ForwardedHeaders:ForwardLimit must be between 1 and 5.";
}
