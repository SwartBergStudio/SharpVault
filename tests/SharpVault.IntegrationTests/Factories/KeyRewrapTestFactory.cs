// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SharpVault.Infrastructure.Encryption;
using SharpVault.IntegrationTests.Encryption;

namespace SharpVault.IntegrationTests.Factories;

public sealed class KeyRewrapTestFactory : ApiTestFactory
{
    public TwoVersionKeyWrapProvider Wraps { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IKeyWrapProvider>();
            services.AddSingleton<IKeyWrapProvider>(Wraps);
        });
    }
}
