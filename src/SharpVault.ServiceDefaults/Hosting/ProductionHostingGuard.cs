// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace SharpVault.ServiceDefaults.Hosting;

public static class ProductionHostingGuard
{
    public const string AllowedHostsKey = "AllowedHosts";
    public const string ForwardedHeadersFlagKey = "FORWARDEDHEADERS_ENABLED";
    public const string ForwardedHeadersEnabledKey = ForwardedHeadersSettings.SectionName + ":" + nameof(ForwardedHeadersSettings.Enabled);

    private const char HostSeparator = ';';
    private const char WildcardCharacter = '*';

    public static void EnsureAllowed(IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        if (environment.IsDevelopment())
        {
            return;
        }

        EnsureAllowedHosts(configuration[AllowedHostsKey]);
        EnsureForwardingFlagNotSet(configuration[ForwardedHeadersFlagKey]);

        var settings = ReadForwardedHeaders(configuration);
        if (settings.Enabled is null)
        {
            throw new InvalidOperationException(ProductionHostingMessages.ForwardedHeadersEnabledRequired);
        }

        var plan = ForwardedHeaderPlan.From(settings);
        if (settings.Enabled == true && plan.Proxies.Count + plan.Networks.Count == 0)
        {
            throw new InvalidOperationException(ProductionHostingMessages.ForwardedHeadersProxiesRequired);
        }
    }

    public static ForwardedHeadersSettings ReadForwardedHeaders(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        try
        {
            return configuration.GetSection(ForwardedHeadersSettings.SectionName).Get<ForwardedHeadersSettings>() ?? new ForwardedHeadersSettings();
        }
        catch (InvalidOperationException)
        {
            throw new InvalidOperationException(ProductionHostingMessages.ForwardedHeadersUnreadable);
        }
    }

    private static void EnsureAllowedHosts(string? allowedHosts)
    {
        var hosts = (allowedHosts ?? string.Empty).Split(HostSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (hosts.Length == 0)
        {
            throw new InvalidOperationException(ProductionHostingMessages.AllowedHostsRequired);
        }

        if (hosts.Any(host => host.Contains(WildcardCharacter, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException(ProductionHostingMessages.AllowedHostsWildcard);
        }
    }

    private static void EnsureForwardingFlagNotSet(string? flag)
    {
        if (bool.TryParse(flag, out var enabled) && enabled)
        {
            throw new InvalidOperationException(ProductionHostingMessages.ForwardedHeadersFlagNotAllowed);
        }
    }
}
