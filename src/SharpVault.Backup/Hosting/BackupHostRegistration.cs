// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SharpVault.Backup.Options;
using SharpVault.Infrastructure.Storage;

namespace SharpVault.Backup.Hosting;

public static class BackupHostRegistration
{
    public static IHostApplicationBuilder AddBackupKey(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddOptions<BackupKeyOptions>()
            .Bind(builder.Configuration.GetSection(BackupKeyOptions.SectionName));
        builder.Services.AddSingleton<IValidateOptions<BackupKeyOptions>, BackupKeyOptionsValidator>();

        return builder;
    }

    public static IHostApplicationBuilder AddBackupTableStorage(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddSharpVaultTableServiceClient();

        return builder;
    }
}
