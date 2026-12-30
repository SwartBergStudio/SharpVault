// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

extern alias WebApp;

using Azure.Data.Tables;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.Factories;
using WebApp::SharpVault.Web.DataProtection;

namespace SharpVault.IntegrationTests.DataProtection;

[Collection(nameof(WebApiTestGroup))]
[Trait("Category", "Security")]
public sealed class DataProtectionHostTests(ApiTestFactory api, WebTestFactory web)
{
    private const string Purpose = "SharpVault.Web.Tests.Payload";
    private const string Payload = "payload-protected-by-one-host";
    private const string UnreachableConnectionString = "DefaultEndpointsProtocol=https;AccountName=devstoreaccount1;AccountKey=AQ==;TableEndpoint=https://127.0.0.1:1/devstoreaccount1;";
    private const string MissingTableName = "DataProtectionKeysMissing";

    [Fact]
    public async Task TwoWebHosts_SharedTable_CookieFromOneAcceptedByOther()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await api.ResetStorageAsync(cancellationToken);
        using var first = web.WithDataProtectionTable(DataProtectionTestHosts.TableFor(api));
        using var second = web.WithDataProtectionTable(DataProtectionTestHosts.TableFor(api));
        var firstProtector = first.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose);
        var secondProtector = second.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose);

        var fromFirst = firstProtector.Protect(Payload);
        var fromSecond = secondProtector.Protect(Payload);

        Assert.Equal(Payload, secondProtector.Unprotect(fromFirst));
        Assert.Equal(Payload, firstProtector.Unprotect(fromSecond));
    }

    [Fact]
    public async Task TwoWebHosts_StartTogether_EachUnprotectsTheOthersPayload()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await api.ResetStorageAsync(cancellationToken);
        using var first = web.WithDataProtectionTable(DataProtectionTestHosts.TableFor(api));
        using var second = web.WithDataProtectionTable(DataProtectionTestHosts.TableFor(api));
        var clients = await Task.WhenAll(
            Task.Run(() => first.CreateClient(), cancellationToken),
            Task.Run(() => second.CreateClient(), cancellationToken));
        try
        {
            var firstProtector = first.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose);
            var secondProtector = second.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose);

            Assert.Equal(Payload, secondProtector.Unprotect(firstProtector.Protect(Payload)));
            Assert.Equal(Payload, firstProtector.Unprotect(secondProtector.Protect(Payload)));
        }
        finally
        {
            foreach (var client in clients)
            {
                client.Dispose();
            }
        }
    }

    [Fact]
    public async Task DataProtection_Logs_ContainNoKeyXml()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await api.ResetStorageAsync(cancellationToken);
        using var host = web.WithDataProtectionTable(DataProtectionTestHosts.TableFor(api));
        var protector = host.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose);
        protector.Protect(Payload);

        Assert.NotEmpty(web.Logs.Entries);
        Assert.False(web.Logs.ContainsText("<key"));
        Assert.False(web.Logs.ContainsText("encryptedSecret"));
        Assert.False(web.Logs.ContainsText("masterKey"));
    }

    [Fact]
    public void StartupCheck_RepositoryThrows_HostDoesNotStart()
    {
        var unreachable = new TableClient(
            UnreachableConnectionString,
            TableNames.DataProtectionKeys,
            new TableClientOptions { Retry = { MaxRetries = 0 } });
        using var host = web.WithDataProtectionTable(unreachable);

        var exception = Record.Exception(() => host.StartExpectingRefusal());

        Assert.NotNull(exception);
        Assert.Contains(WebDataProtectionMessages.KeyRingUnavailable, exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task StartupCheck_TableMissing_Fails()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await api.ResetStorageAsync(cancellationToken);
        var missing = new TableClient(api.AzuriteConnectionString, MissingTableName, new TableClientOptions());
        using var host = web.WithDataProtectionTable(missing);

        var exception = Record.Exception(() => host.StartExpectingRefusal());

        Assert.NotNull(exception);
        Assert.Contains(WebDataProtectionMessages.KeyRingUnavailable, exception.ToString(), StringComparison.Ordinal);
    }

}
