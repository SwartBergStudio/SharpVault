// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net;
using SharpVault.IntegrationTests.Factories;

namespace SharpVault.IntegrationTests.ApiTests;

[Collection(nameof(ProductionTestGroup))]
[Trait("Category", "Security")]
public sealed class ProductionHostFilteringTests(ProductionApiTestFactory factory)
{
    public static TheoryData<string, string, HttpStatusCode> HostRows() => new()
    {
        { "/alive", "localhost", HttpStatusCode.OK },
        { "/alive", "evil.example", HttpStatusCode.BadRequest },
        { "/alive", "localhost.evil.example", HttpStatusCode.BadRequest },
        { "/health", "evil.example", HttpStatusCode.BadRequest },
    };

    [Theory]
    [MemberData(nameof(HostRows))]
    public async Task UnknownHost_Production_Returns400(string path, string host, HttpStatusCode expected)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = factory.CreateUnauthenticatedClient();
        client.DefaultRequestHeaders.Host = host;

        var response = await client.GetAsync(path, cancellationToken);

        Assert.Equal(expected, response.StatusCode);
    }
}
