// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace SharpVault.ServiceDefaults.Hosting;

public static class ProductionHostingExtensions
{
    public static TBuilder AddProductionHosting<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        ProductionHostingGuard.EnsureAllowed(builder.Configuration, builder.Environment);
        var plan = ForwardedHeaderPlan.From(ProductionHostingGuard.ReadForwardedHeaders(builder.Configuration));
        builder.Services.Configure<ForwardedHeadersOptions>(options => ApplyPlan(options, plan));
        return builder;
    }

    public static WebApplication UseProductionHosting(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        if (ProductionHostingGuard.ReadForwardedHeaders(app.Configuration).Enabled == true)
        {
            app.UseForwardedHeaders();
        }

        return app;
    }

    private static void ApplyPlan(ForwardedHeadersOptions options, ForwardedHeaderPlan plan)
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        foreach (var proxy in plan.Proxies)
        {
            options.KnownProxies.Add(proxy);
        }

        foreach (var network in plan.Networks)
        {
            options.KnownIPNetworks.Add(network);
        }

        options.ForwardLimit = plan.ForwardLimit;
    }
}
