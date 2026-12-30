// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Support;

namespace SharpVault.IntegrationTests.WebTests;

[Collection(nameof(LocalModeTestGroup))]
[Trait("Category", "Security")]
public sealed class LocalPickerForwardedHeadersTests(LocalWebTestFactory factory)
{
    private const string PickerPath = "/account/local-sign-in";
    private const string ForwardedForHeader = "X-Forwarded-For";

    public static TheoryData<bool, string?> ForwardedRows() => new()
    {
        { true, null },
        { false, ForwardedForHeader },
    };

    [Theory]
    [MemberData(nameof(ForwardedRows))]
    public async Task Picker_ConfiguredForwardedHeadersEnabled_Returns404(bool forwardingEnabled, string? forwardedHeader)
    {
        var response = await GetPickerAsync(forwardingEnabled, forwardedHeader);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Picker_NoForwardingConfiguredOrHeaders_ReturnsOk()
    {
        var response = await GetPickerAsync(forwardingEnabled: false, forwardedHeader: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<HttpResponseMessage> GetPickerAsync(bool forwardingEnabled, string? forwardedHeader)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var configured = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("ForwardedHeaders:Enabled", forwardingEnabled ? "true" : "false"));
        using var client = configured.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = false,
        });
        if (forwardedHeader is not null)
        {
            client.DefaultRequestHeaders.Add(forwardedHeader, "6.6.6.6");
        }

        return await client.GetAsync(PickerPath, cancellationToken);
    }
}
