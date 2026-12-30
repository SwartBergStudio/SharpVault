// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Authentication.WebGateway;

namespace SharpVault.Api.Security;

public sealed class WebGatewayLinkAvailability(IOptions<WebGatewayOptions> gateway) : IOneTimeLinkAvailability
{
    public bool IsAvailable
    {
        get
        {
            var key = gateway.Value.NormalizedKey;
            return key is not null && key.Length >= WebGatewayOptions.MinimumKeyLength;
        }
    }
}
