// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using SharpVault.Dtos.Audit;
using SharpVault.IntegrationTests.ApiTests.OneTimeLinks;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Support;
using SharpVault.IntegrationTests.Vault;

namespace SharpVault.IntegrationTests.ApiTests.Audit;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class AuditOneTimeLinkTests(ApiTestFactory factory) : OneTimeLinkTestBase(factory)
{
    [Fact]
    public async Task SecretActivity_LinkOpenedByVisitor_ResponseHasNoAddress()
    {
        await WarmUpAsync(Owner);
        var secret = await NewSecretAsync();
        var linkId = await CreateLinkAsync(secret.Id, NewPayload(out _));
        using var open = await OpenAsync(linkId, TestAddresses.Browser, OpenAgent);
        Assert.True(open.IsSuccessStatusCode);

        using var response = await AuditApi.SecretActivityAsync(ClientFor(Owner), secret.Id, null, Token);
        var body = await response.Content.ReadAsStringAsync(Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = JsonSerializer.Deserialize<SecretActivityPageDto>(body, VaultTestApi.Json);
        Assert.Contains(page!.Items, item => item.EventType == AuditEventTypeDto.OneTimeLinkOpened);
        Assert.DoesNotContain(TestAddresses.Browser, body, StringComparison.Ordinal);
        Assert.DoesNotContain(OpenAgent, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AuditExport_UserAgentFormula_IsNeutralised()
    {
        await WarmUpAsync(Owner);
        var secret = await NewSecretAsync();
        var linkId = await CreateLinkAsync(secret.Id, NewPayload(out _));
        using var open = await OpenAsync(linkId, TestAddresses.Browser, "=HYPERLINK(\"https://sv-formula.test\")");
        Assert.True(open.IsSuccessStatusCode);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await using var host = AuditApi.WithRaisedExportLimit(Factory);
        using var admin = CreateClientFor(host, TestTokens.Create(TestUsers.Admin));

        var export = await AuditApi.ExportDtoAsync(admin, AuditApi.Query(today.AddDays(-6), today), Token);

        Assert.Contains("\"'=HYPERLINK", export.Csv, StringComparison.Ordinal);
        Assert.DoesNotContain("\"=HYPERLINK", export.Csv, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AuditExport_LogsContainNoCsvOrUserAgent()
    {
        await WarmUpAsync(Owner);
        var agentMarker = "SV-AGENT-" + Guid.NewGuid().ToString("N");
        var secret = await NewSecretAsync();
        var linkId = await CreateLinkAsync(secret.Id, NewPayload(out _));
        using var open = await OpenAsync(linkId, TestAddresses.Browser, agentMarker);
        Assert.True(open.IsSuccessStatusCode);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await using var host = AuditApi.WithRaisedExportLimit(Factory);
        using var admin = CreateClientFor(host, TestTokens.Create(TestUsers.Admin));

        _ = await AuditApi.ExportDtoAsync(admin, AuditApi.Query(today.AddDays(-6), today), Token);

        AssertLogsDoNotContain(agentMarker, "OccurredAtUtc");
    }
}
