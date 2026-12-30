// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.ServiceDefaults.Hosting;

public sealed class ForwardedHeadersSettings
{
    public const string SectionName = "ForwardedHeaders";
    public const int MinForwardLimit = 1;
    public const int MaxForwardLimit = 5;

    public bool? Enabled { get; set; }

    public string[] KnownProxies { get; set; } = [];

    public string[] KnownNetworks { get; set; } = [];

    public int ForwardLimit { get; set; } = MinForwardLimit;
}
