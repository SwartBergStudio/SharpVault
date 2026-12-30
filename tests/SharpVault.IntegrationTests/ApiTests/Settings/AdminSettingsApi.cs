// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Net.Http.Json;
using Azure.Data.Tables;
using SharpVault.Dtos;
using SharpVault.Dtos.Settings;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Authentication;

namespace SharpVault.IntegrationTests.ApiTests.Settings;

public static class AdminSettingsApi
{
    public const string IfMatch = "If-Match";
    public const string Unsaved = "unsaved";
    public const string SettingsPartition = "organisation";
    public const string SettingsRow = "current";

    public static Task<HttpResponseMessage> GetAsync(HttpClient client, CancellationToken cancellationToken) =>
        client.GetAsync(ApiRoutes.AdminSettings, cancellationToken);

    public static async Task<OrganisationSettingsDto> ReadAsync(HttpClient client, CancellationToken cancellationToken)
    {
        using var response = await GetAsync(client, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<OrganisationSettingsDto>(cancellationToken)
            ?? throw new InvalidOperationException("The settings response had no body.");
    }

    public static async Task<HttpResponseMessage> PutAsync(
        HttpClient client,
        UpdateOrganisationSettingsRequestDto body,
        string? ifMatch,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, ApiRoutes.AdminSettings)
        {
            Content = JsonContent.Create(body),
        };
        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation(IfMatch, ifMatch);
        }

        return await client.SendAsync(request, cancellationToken);
    }

    public static async Task<OrganisationSettingsDto> SaveAsync(
        HttpClient client,
        UpdateOrganisationSettingsRequestDto body,
        string ifMatch,
        CancellationToken cancellationToken)
    {
        using var response = await PutAsync(client, body, ifMatch, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<OrganisationSettingsDto>(cancellationToken)
            ?? throw new InvalidOperationException("The save response had no body.");
    }

    public static UpdateOrganisationSettingsRequestDto BodyFrom(OrganisationSettingsDto current) => new()
    {
        AllowGuests = current.AllowGuests,
        OneTimeLinksEnabled = current.OneTimeLinksEnabled,
        OneTimeLinkMaxLifetimeMinutes = current.OneTimeLinkMaxLifetimeMinutes,
        TransferRequestLifetimeMinutes = current.TransferRequestLifetimeMinutes,
        IdleLockTimeoutSeconds = current.IdleLockTimeoutSeconds,
        ClipboardClearSeconds = current.ClipboardClearSeconds,
    };

    public static async Task<TableEntity?> ReadRowAsync(ApiTestFactory factory, CancellationToken cancellationToken)
    {
        var response = await factory.StorageAdminClient.GetTableClient(TableNames.Settings)
            .GetEntityIfExistsAsync<TableEntity>(SettingsPartition, SettingsRow, cancellationToken: cancellationToken);
        return response.HasValue ? response.Value : null;
    }

    public static async Task SeedRowAsync(ApiTestFactory factory, int idleSeconds, int clipboardSeconds, CancellationToken cancellationToken)
    {
        var entity = new TableEntity(SettingsPartition, SettingsRow)
        {
            ["IdleLockTimeoutSeconds"] = idleSeconds,
            ["ClipboardClearSeconds"] = clipboardSeconds,
        };
        await factory.StorageAdminClient.GetTableClient(TableNames.Settings).UpsertEntityAsync(entity, cancellationToken: cancellationToken);
    }

    public static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
}
