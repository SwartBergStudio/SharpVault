// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using FluentValidation;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SharpVault.Application.Common.Behaviors;
using SharpVault.Application.Common.Diagnostics;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Features.Audit.Common;
using SharpVault.Application.Features.KeyRotation;
using SharpVault.Application.Features.OneTimeLinks.Common;
using SharpVault.Application.Features.Settings.Common;
using SharpVault.Application.Features.Sharing.Common;
using SharpVault.Application.Features.Tenancy;
using SharpVault.Application.Features.Transfers.Common;
using SharpVault.Application.Features.Transfers.Job;
using SharpVault.Application.Features.Users.Access;
using SharpVault.Application.Features.Users.Common;
using SharpVault.Application.Features.Users.Scheduling;
using SharpVault.Application.Features.Vault.Common;
using SharpVault.Application.Features.Vault.RecycleBin;
using SharpVault.Application.Mapping;

namespace SharpVault.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;

        services.AddValidatorsFromAssembly(assembly);
        services.AddMediator(options => options.EnablePersistence = false, assembly);
        services.AddApplicationMappings();
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        services.AddSingleton<SharpVaultMetrics>();
        services.AddSingleton<LockedAccessAuditThrottle>();
        services.AddSingleton<IUserAccessGate, UserAccessGate>();
        services.AddSingleton<IGuestAccessPolicy, StoredGuestAccessPolicy>();
        services.AddSingleton<IOneTimeLinkPolicy, StoredOneTimeLinkPolicy>();
        services.AddSingleton<CachedSettingsProvider>();
        services.AddSingleton<ISettingsProvider>(provider => provider.GetRequiredService<CachedSettingsProvider>());
        services.AddSingleton<ConfiguredSettingsDefaults>();
        services.AddSingleton<IValidateOptions<SessionTimeoutOptions>, SessionTimeoutOptionsValidator>();
        services.AddSingleton<IValidateOptions<UserAccessOptions>, UserAccessOptionsValidator>();
        services.AddSingleton<VaultKeyRingService>();
        services.AddScoped<VaultAuditWriter>();
        services.AddScoped<AdminActorGuard>();
        services.AddScoped<AuditNameResolver>();
        services.AddScoped<UserStatusWriter>();
        services.AddSingleton<AdminAuditWriter>();
        services.AddSingleton<LockConsequences>();
        services.AddSingleton<OneTimeLinkAuditWriter>();
        services.AddSingleton<OneTimeLinkRevoker>();
        services.AddSingleton<IOneTimeLinkPurger, OneTimeLinkPurger>();
        services.AddScoped<ShareAccessResolver>();
        services.AddScoped<ShareManagementGate>();
        services.AddScoped<ISecretAccessPolicy, SecretAccessPolicy>();
        services.AddSingleton<ShareGrantService>();
        services.AddSingleton<ITransferJobSignal, TransferJobSignal>();
        services.AddSingleton<TransferAdmission>();
        services.AddSingleton<TransferGate>();
        services.AddSingleton<TransferPreflightPhase>();
        services.AddSingleton<TransferStagePhase>();
        services.AddSingleton<TransferReleasePhase>();
        services.AddSingleton<TransferPublishPhase>();
        services.AddSingleton<TransferReassignPhase>();
        services.AddSingleton<TransferCompletionPhase>();
        services.AddSingleton<TransferLifecyclePhase>();
        services.AddSingleton<ITransferJobRunner, TransferJobRunner>();
        services.AddOptions<RecycleBinPurgerOptions>();
        services.AddSingleton<RecycledItemEraser>();
        services.AddSingleton<IRecycleBinPurger, RecycleBinPurger>();
        services.AddSingleton<IScheduledLockRunner, ScheduledLockRunner>();
        services.AddSingleton<IDataKeyRewrapper, DataKeyRewrapper>();

        return services;
    }
}
