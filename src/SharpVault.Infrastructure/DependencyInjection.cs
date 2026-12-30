// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SharpVault.Application.Common.Diagnostics;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Features.KeyRotation;
using SharpVault.Application.Features.OneTimeLinks.Common;
using SharpVault.Application.Features.Transfers.Common;
using SharpVault.Application.Features.Users.Scheduling;
using SharpVault.Application.Features.Vault.RecycleBin;
using SharpVault.Application.Mapping;
using SharpVault.Infrastructure.Audit;
using SharpVault.Infrastructure.Encryption;
using SharpVault.Infrastructure.Maintenance;
using SharpVault.Infrastructure.OneTimeLinks;
using SharpVault.Infrastructure.Settings;
using SharpVault.Infrastructure.RateLimiting;
using SharpVault.Infrastructure.Sharing;
using SharpVault.Infrastructure.Storage;
using SharpVault.Infrastructure.Transfers;
using SharpVault.Infrastructure.Users;
using SharpVault.Infrastructure.Vaults;

namespace SharpVault.Infrastructure;

public static class DependencyInjection
{
    public static IHostApplicationBuilder AddInfrastructure(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddSharpVaultTableServiceClient();
        builder.Services.AddSingleton(new TableStorageTableSet(TableNames.All));
        builder.Services.AddHostedService<TableStorageInitializer>();
        builder.Services.AddHostedService<RestoreMarkerStartupCheck>();
        builder.Services.TryAddSingleton(TimeProvider.System);
        MappingConfig.EnsureRegistered(typeof(DependencyInjection).Assembly);
        builder.Services.AddSingleton<IUserStore, TableUserStore>();
        builder.Services.AddSingleton<ILockScheduleStore, TableLockScheduleStore>();
        builder.Services.AddSingleton<TableAuditLog>();
        builder.Services.AddSingleton<IAuditLog>(provider =>
            new MeteredAuditLog(provider.GetRequiredService<TableAuditLog>(), provider.GetRequiredService<SharpVaultMetrics>()));
        builder.Services.AddSingleton<IAuditLogReader, TableAuditLogReader>();
        builder.Services.AddSingleton<IUserAccessCache, UserAccessCache>();
        builder.Services.AddSingleton<IVaultStore, TableVaultStore>();
        builder.Services.AddSingleton<IWrappedKeyStore, TableWrappedKeyStore>();
        builder.Services.AddSingleton<IShareInboxStore, TableShareInboxStore>();
        builder.Services.AddSingleton<IMaintenanceLeaseStore, TableMaintenanceLeaseStore>();
        builder.Services.AddSingleton<ITransferJobStore, TableTransferJobStore>();
        builder.Services.AddSingleton<ITransferStagingStore, TableTransferStagingStore>();
        builder.Services.AddSingleton<ISessionRevocationLedger, TableSessionRevocationLedger>();
        builder.Services.AddSingleton<IOneTimeLinkStore, TableOneTimeLinkStore>();
        builder.Services.AddSingleton<ISettingsStore, TableSettingsStore>();
        builder.Services.AddOptions<OneTimeLinkOptions>()
            .Bind(builder.Configuration.GetSection(OneTimeLinkOptions.SectionName))
            .ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<OneTimeLinkOptions>, OneTimeLinkOptionsValidator>();
        builder.Services.AddHostedService<OneTimeLinkPurgeService>();
        builder.Services.AddHostedService<SessionRevocationPurgeService>();
        builder.Services.AddSingleton<IRevealQuotaStore, TableRevealQuotaStore>();
        builder.Services.AddOptions<RecycleBinPurgeOptions>()
            .Bind(builder.Configuration.GetSection(RecycleBinPurgeOptions.SectionName))
            .ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<RecycleBinPurgeOptions>, RecycleBinPurgeOptionsValidator>();
        builder.Services.AddOptions<RecycleBinPurgerOptions>()
            .Configure<IOptions<RecycleBinPurgeOptions>>((target, source) => target.LeaseDuration = source.Value.LeaseDuration);
        builder.Services.AddHostedService<RecycleBinPurgeService>();
        builder.Services.AddHostedService<RevealQuotaPurgeService>();
        builder.Services.AddOptions<ScheduledLockOptions>()
            .Bind(builder.Configuration.GetSection(ScheduledLockOptions.SectionName))
            .ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<ScheduledLockOptions>, ScheduledLockOptionsValidator>();
        builder.Services.AddHostedService<ScheduledLockService>();
        builder.Services.AddOptions<KeyRewrapOptions>()
            .Bind(builder.Configuration.GetSection(KeyRewrapOptions.SectionName))
            .ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<KeyRewrapOptions>, KeyRewrapOptionsValidator>();
        builder.Services.AddHostedService<KeyRewrapService>();
        builder.Services.AddOptions<TransferOptions>()
            .Bind(builder.Configuration.GetSection(TransferOptions.SectionName))
            .ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<TransferOptions>, TransferOptionsValidator>();
        builder.Services.AddHostedService<TransferJobService>();
        builder.AddEncryption();

        return builder;
    }
}
