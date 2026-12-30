// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using SharpVault.Application.Common.Diagnostics;
using SharpVault.Infrastructure.Encryption;
using SharpVault.Infrastructure.Encryption.KeyVault;
using SharpVault.IntegrationTests.Encryption;
using SharpVault.IntegrationTests.Support;

namespace SharpVault.IntegrationTests.Factories;

public sealed class KeyVaultRewrapTestFactory : ApiTestFactory
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromHours(1);

    public KeyVaultRewrapTestFactory()
    {
        Vault = new TwoVersionKeyVault();
        Clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        KeyWrapProvider = NewInstance();
    }

    public TwoVersionKeyVault Vault { get; }

    public FakeTimeProvider Clock { get; }

    public KeyVaultKeyWrapProvider KeyWrapProvider { get; }

    public KeyVaultKeyWrapProvider NewInstance() =>
        new(
            Vault,
            Options.Create(new EncryptionOptions
            {
                Provider = KeyWrapProviderKind.KeyVault,
                KeyVaultKeyId = TwoVersionKeyVault.KeyId,
                KeyVaultRefreshInterval = RefreshInterval,
            }),
            Clock,
            new KeyVaultHealthState(),
            new SharpVaultMetrics(new TestMeterFactory()),
            NullLogger<KeyVaultKeyWrapProvider>.Instance);

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        Vault.Dispose();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IKeyWrapProvider>();
            services.AddSingleton<IKeyWrapProvider>(KeyWrapProvider);
        });
    }
}
