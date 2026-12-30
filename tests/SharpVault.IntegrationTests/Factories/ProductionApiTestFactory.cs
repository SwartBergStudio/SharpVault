// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SharpVault.Infrastructure.Encryption;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Logging;
using SharpVault.IntegrationTests.Support;

namespace SharpVault.IntegrationTests.Factories;

public sealed class ProductionApiTestFactory : WebApplicationFactory<Program>
{
    public const string ServiceUri = "https://sharpvaultfoundationtest.table.core.windows.net/";

    public const string KeyVaultKeyId = "https://sharpvaultfoundationtest.vault.azure.net/keys/sharpvault-kek";

    public CapturingLoggerProvider Logs { get; } = new();

    public HttpClient CreateUnauthenticatedClient() =>
        CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });

    private static readonly Type[] StorageStartupChecks = [typeof(TableStorageInitializer), typeof(RestoreMarkerStartupCheck)];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Production);
        builder.UseSetting("AllowedHosts", "localhost");
        builder.UseSetting("ForwardedHeaders:Enabled", "false");
        builder.UseSetting($"ConnectionStrings:{TableStorageConnection.Name}", ServiceUri);
        TestIdentityProvider.ApplyApiSettings(builder);
        builder.UseSetting($"{EncryptionOptions.SectionName}:{nameof(EncryptionOptions.KeyVaultKeyId)}", KeyVaultKeyId);
        builder.UseSetting("RecycleBinPurge:Enabled", "false");
        builder.UseSetting("KeyRewrap:Enabled", "false");
        builder.UseSetting("Transfers:Enabled", "false");
        builder.UseSetting("VaultRateLimits:RequestsPerMinute", "100000");
        builder.UseSetting("VaultRateLimits:RevealsPerMinute", "100000");
        builder.UseSetting("VaultRateLimits:ShareWritesPerMinute", "100000");
        builder.UseSetting("VaultRateLimits:DirectorySearchesPerMinute", "100000");
        builder.UseSetting("VaultRateLimits:AdminActionsPerMinute", "100000");
        builder.UseSetting("WebGateway:Key", TestWebGateway.Key);
        builder.UseSetting("Logging:LogLevel:Default", "Debug");
        builder.UseSetting("Logging:LogLevel:Microsoft", "Debug");
        builder.UseSetting("Logging:LogLevel:Microsoft.AspNetCore", "Debug");
        builder.UseSetting("Logging:LogLevel:System", "Debug");
        builder.ConfigureLogging(logging => logging.AddProvider(Logs));
        builder.ConfigureTestServices(services =>
        {
            TestIdentityProvider.ConfigureApi(services);
            var storageStartupChecks = services
                .Where(descriptor => descriptor.ServiceType == typeof(IHostedService)
                    && descriptor.ImplementationType is { } implementation
                    && StorageStartupChecks.Contains(implementation))
                .ToList();
            foreach (var check in storageStartupChecks)
            {
                services.Remove(check);
            }
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        EntraModeAssertion.Assert(host.Services);
        return host;
    }
}
