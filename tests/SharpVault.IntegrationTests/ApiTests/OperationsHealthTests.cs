// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.AspNetCore.TestHost;
using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using SharpVault.Domain.Encryption;
using SharpVault.Infrastructure.Encryption;
using SharpVault.Infrastructure.Encryption.KeyVault;
using SharpVault.IntegrationTests.Encryption;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Support;
using SharpVault.ServiceDefaults;

namespace SharpVault.IntegrationTests.ApiTests;

[Collection(nameof(StorageTestGroup))]
public sealed class OperationsHealthTests(ApiTestFactory factory) : BaseIntegrationTest(factory)
{
    private const string DegradedBody = "Degraded";
    private const string HealthyBody = "Healthy";
    private const int FloodRequests = 20;

    [Fact]
    [Trait("Category", "Security")]
    [Trait("Category", "Performance")]
    public async Task Health_AnonymousFlood_MakesNoKeyVaultCall()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var vaultInner = new TwoVersionKeyVault();
        var vault = new CountingKeyVaultFactory(vaultInner);
        using var isolated = CreateKeyVaultHost(vault);
        using var client = isolated.CreateClient();
        var vaultCallsBefore = vault.Calls;
        StorageRequests.Clear();

        for (var i = 0; i < FloodRequests; i++)
        {
            var response = await client.GetAsync($"{HealthEndpoints.HealthPath}?x={Guid.NewGuid()}", cancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Equal(vaultCallsBefore, vault.Calls);
        Assert.Equal(1, StorageRequests.Count);
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task Health_DegradedOrUnhealthy_BodyIsOnlyTheStatusWord()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var vaultInner = new TwoVersionKeyVault();
        using var isolated = CreateKeyVaultHost(new CountingKeyVaultFactory(vaultInner));
        isolated.Services.GetRequiredService<KeyVaultHealthState>().RecordFailure(DateTimeOffset.UtcNow);
        using var client = isolated.CreateClient();

        var response = await client.GetAsync(HealthEndpoints.HealthPath, cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        Assert.Equal(DegradedBody, body);
        Assert.DoesNotContain(TwoVersionKeyVault.KeyId, body, StringComparison.Ordinal);
        Assert.DoesNotContain(TwoVersionKeyVault.KeyId, string.Join(',', response.Headers.SelectMany(header => header.Value)), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task Health_KeyVaultFailing_Returns200Degraded()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var vaultInner = new TwoVersionKeyVault();
        using var isolated = CreateKeyVaultHost(new CountingKeyVaultFactory(vaultInner));
        isolated.Services.GetRequiredService<KeyVaultHealthState>().RecordFailure(DateTimeOffset.UtcNow);
        using var client = isolated.CreateClient();

        var response = await client.GetAsync(HealthEndpoints.HealthPath, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Health_KeyVaultRecoveredAfterFailure_ReturnsHealthy()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var vaultInner = new TwoVersionKeyVault();
        using var isolated = CreateKeyVaultHost(new CountingKeyVaultFactory(vaultInner));
        var health = isolated.Services.GetRequiredService<KeyVaultHealthState>();
        health.RecordFailure(DateTimeOffset.UtcNow);
        health.RecordSuccess(DateTimeOffset.UtcNow);
        using var client = isolated.CreateClient();

        var response = await client.GetAsync(HealthEndpoints.HealthPath, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HealthyBody, await response.Content.ReadAsStringAsync(cancellationToken));
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task Health_AnonymousPost_Returns401()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var vaultInner = new TwoVersionKeyVault();
        using var isolated = CreateKeyVaultHost(new CountingKeyVaultFactory(vaultInner));
        using var client = isolated.CreateClient();

        var response = await client.PostAsync(HealthEndpoints.HealthPath, new StringContent("{}"), cancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private WebApplicationFactory<Program> CreateKeyVaultHost(CountingKeyVaultFactory vault) =>
        Factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting($"{EncryptionOptions.SectionName}:{nameof(EncryptionOptions.Provider)}", nameof(KeyWrapProviderKind.KeyVault));
            builder.UseSetting($"{EncryptionOptions.SectionName}:{nameof(EncryptionOptions.KeyVaultKeyId)}", TwoVersionKeyVault.KeyId);
            builder.ConfigureTestServices(services => services.AddSingleton<IKeyVaultCryptographyClientFactory>(vault));
        });
}
