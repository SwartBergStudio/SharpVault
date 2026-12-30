// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net;

namespace SharpVault.ServiceDefaults.Hosting;

internal sealed record ForwardedHeaderPlan(IReadOnlyList<IPAddress> Proxies, IReadOnlyList<IPNetwork> Networks, int ForwardLimit)
{
    private const int MappedIPv4PrefixOffset = 96;

    public static ForwardedHeaderPlan From(ForwardedHeadersSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var proxies = new List<IPAddress>();
        var networks = new List<IPNetwork>();
        foreach (var entry in settings.KnownProxies.Concat(settings.KnownNetworks))
        {
            AddEntry(entry, proxies, networks);
        }

        return new ForwardedHeaderPlan(proxies, networks, ValidatedLimit(settings.ForwardLimit));
    }

    private static void AddEntry(string? entry, List<IPAddress> proxies, List<IPNetwork> networks)
    {
        var value = entry?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            throw new InvalidOperationException(ProductionHostingMessages.ForwardedHeadersEntryInvalid);
        }

        if (IPAddress.TryParse(value, out var address))
        {
            if (TrustsEveryAddress(address))
            {
                throw new InvalidOperationException(ProductionHostingMessages.ForwardedHeadersTrustsAll);
            }

            proxies.Add(address);
            return;
        }

        if (!IPNetwork.TryParse(value, out var network))
        {
            throw new InvalidOperationException(ProductionHostingMessages.ForwardedHeadersEntryInvalid);
        }

        if (EffectivePrefixLength(network) == 0)
        {
            throw new InvalidOperationException(ProductionHostingMessages.ForwardedHeadersTrustsAll);
        }

        networks.Add(network);
    }

    private static int ValidatedLimit(int forwardLimit)
    {
        if (forwardLimit < ForwardedHeadersSettings.MinForwardLimit || forwardLimit > ForwardedHeadersSettings.MaxForwardLimit)
        {
            throw new InvalidOperationException(ProductionHostingMessages.ForwardLimitOutOfRange);
        }

        return forwardLimit;
    }

    private static bool TrustsEveryAddress(IPAddress address)
    {
        var normalized = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        return normalized.Equals(IPAddress.Any) || normalized.Equals(IPAddress.IPv6Any);
    }

    private static int EffectivePrefixLength(IPNetwork network)
    {
        var mapped = network.BaseAddress.IsIPv4MappedToIPv6 && network.PrefixLength >= MappedIPv4PrefixOffset;
        return mapped ? network.PrefixLength - MappedIPv4PrefixOffset : network.PrefixLength;
    }
}
