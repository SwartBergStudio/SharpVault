// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using SharpVault.Domain.Audit;
using SharpVault.Dtos;
using SharpVault.Dtos.Vault;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Support.Diagnostics;

namespace SharpVault.IntegrationTests.ApiTests.Operations;

[Collection(nameof(StorageTestGroup))]
public sealed class OperationsMeterTests(ApiTestFactory factory) : IAsyncLifetime
{
    private const string AuditInstrument = "sharpvault.audit.entries";
    private const string EventKey = "event";
    private const string OutcomeKey = "outcome";
    private const string WrittenOutcome = "written";
    private const string SecretName = "meter-export-name";
    private const string SecretValue = "meter-export-value";

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await factory.ResetStorageAsync(CancellationToken.None);
        GC.SuppressFinalize(this);
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task Meter_AuditedRequestThroughTheHost_CountsTheAuditEntryOnce()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var meters = new CapturingMeterFactory();
        using var capture = new MetricCapture(meters);
        await using var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IMeterFactory>(meters)));
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestTokens.Create(TestUsers.User));

        using var response = await client.PostAsJsonAsync(
            ApiRoutes.VaultSecrets,
            new CreateSecretRequestDto { Type = SecretTypeDto.Login, Name = SecretName, Value = SecretValue },
            cancellationToken);

        response.EnsureSuccessStatusCode();
        Assert.Equal(1, capture.Sum(
            AuditInstrument,
            MetricCapture.Tag(EventKey, nameof(AuditEventType.SecretCreated)),
            MetricCapture.Tag(OutcomeKey, WrittenOutcome)));
    }
}
