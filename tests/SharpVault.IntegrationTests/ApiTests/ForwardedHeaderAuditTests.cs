// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using SharpVault.Domain.Audit;
using SharpVault.Dtos;
using SharpVault.Dtos.Vault;
using SharpVault.IntegrationTests.ApiTests.Vault;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Support;

namespace SharpVault.IntegrationTests.ApiTests;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class ForwardedHeaderAuditTests(ApiTestFactory factory) : VaultFunctionalTestBase(factory)
{
    private const string TrustedProxy = "10.0.0.1";
    private const string UntrustedPeer = "192.0.2.10";
    private const string ForgedAddress = "6.6.6.6";
    private const string VisitorAddress = "203.0.113.7";

    public static TheoryData<string, string> ForgedChains() => new()
    {
        { $"{ForgedAddress}, {VisitorAddress}", VisitorAddress },
        { $"{ForgedAddress}, 7.7.7.7, 8.8.8.8, {VisitorAddress}", VisitorAddress },
    };

    [Fact]
    public async Task ForwardedFor_UntrustedPeer_AuditIpIsConnection()
    {
        var secret = await NewSecretAsync();

        var status = await RevealAsync(secret.Id, UntrustedPeer, ForgedAddress);

        Assert.Equal(HttpStatusCode.OK, status);
        var row = Assert.Single(await VaultAuditRowsAsync(AuditEventType.SecretValueRevealed));
        Assert.Equal(UntrustedPeer, row.GetString("IpAddress"));
    }

    [Theory]
    [MemberData(nameof(ForgedChains))]
    public async Task ForwardedFor_ClientPrependedHop_RightmostTrustedValueUsed(string forwardedFor, string expected)
    {
        var secret = await NewSecretAsync();

        var status = await RevealAsync(secret.Id, TrustedProxy, forwardedFor);

        Assert.Equal(HttpStatusCode.OK, status);
        var row = Assert.Single(await VaultAuditRowsAsync(AuditEventType.SecretValueRevealed));
        Assert.Equal(expected, row.GetString("IpAddress"));
    }

    [Fact]
    public async Task UseProductionHosting_TrustedProxy_AuditRowHasVisitorIp()
    {
        var secret = await NewSecretAsync();

        var status = await RevealAsync(secret.Id, TrustedProxy, VisitorAddress);

        Assert.Equal(HttpStatusCode.OK, status);
        var row = Assert.Single(await VaultAuditRowsAsync(AuditEventType.SecretValueRevealed));
        Assert.Equal(VisitorAddress, row.GetString("IpAddress"));
    }

    private async Task<HttpStatusCode> RevealAsync(Guid secretId, string peer, string forwardedFor)
    {
        using var forwarded = Factory.WithWebHostBuilder(ConfigureTrustedProxy);
        var route = ApiRoutes.VaultSecretReveal.Replace("{secretId:guid}", secretId.ToString("D"));
        using var request = new HttpRequestMessage(HttpMethod.Post, route)
        {
            Content = JsonContent.Create(new RevealSecretRequestDto { Field = RevealFieldDto.Value, Intent = RevealIntentDto.View }),
        };
        request.Headers.TryAddWithoutValidation(ClientAddressProofs.ForwardedForHeader, forwardedFor);
        using var client = ClientAddressProofs.ClientFrom(forwarded.Server, peer, Caller);
        using var response = await client.SendAsync(request, Token);
        return response.StatusCode;
    }

    private static void ConfigureTrustedProxy(IWebHostBuilder builder)
    {
        builder.UseSetting("ForwardedHeaders:Enabled", "true");
        builder.UseSetting("ForwardedHeaders:KnownProxies:0", TrustedProxy);
    }
}
