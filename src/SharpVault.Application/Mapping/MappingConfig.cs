// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Reflection;
using Mapster;
using MapsterMapper;
using Microsoft.Extensions.DependencyInjection;

namespace SharpVault.Application.Mapping;

public static class MappingConfig
{
    private static readonly Lock Gate = new();
    private static readonly HashSet<Assembly> Registered = [];

    /// <summary>
    /// Adds an assembly's mappings to the shared configuration once per process. Adding them again while another
    /// host maps an object makes that mapping fail.
    /// </summary>
    public static void EnsureRegistered(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        lock (Gate)
        {
            if (Registered.Contains(assembly))
            {
                return;
            }

            TypeAdapterConfig.GlobalSettings.Scan(assembly);
            Registered.Add(assembly);
        }
    }

    public static IServiceCollection AddApplicationMappings(this IServiceCollection services)
    {
        EnsureRegistered(typeof(MappingConfig).Assembly);

        services.AddSingleton(TypeAdapterConfig.GlobalSettings);
        services.AddScoped<IMapper, ServiceMapper>();

        return services;
    }
}
