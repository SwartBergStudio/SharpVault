// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Net.Http.Json;
using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Domain.Audit;
using SharpVault.Dtos;
using SharpVault.Dtos.Audit;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Storage;

namespace SharpVault.IntegrationTests.ApiTests.Audit;

public static class AuditApi
{
    private const string DateFormat = "yyyy-MM-dd";
    private const int AppendParallelism = 16;
    private const int RaisedExportsPerMinute = 1000;

    public static readonly DateOnly WindowStart = new(2023, 1, 31);

    public static readonly DateOnly WindowEnd = new(2023, 5, 1);

    public static readonly DateTimeOffset WindowStartInstant = new(2023, 1, 31, 0, 0, 0, TimeSpan.Zero);

    public static string Day(DateOnly day) => day.ToString(DateFormat, CultureInfo.InvariantCulture);

    public static string Query(DateOnly from, DateOnly to, string? userId = null, string? eventTypes = null, int? pageSize = null, string? token = null) =>
        Query(Day(from), Day(to), userId, eventTypes, pageSize, token);

    public static string Query(string? from, string? to, string? userId = null, string? eventTypes = null, int? pageSize = null, string? token = null)
    {
        var parts = new List<string>();
        AddPair(parts, ApiQuery.From, from);
        AddPair(parts, ApiQuery.To, to);
        AddPair(parts, ApiQuery.UserId, userId);
        AddPair(parts, ApiQuery.EventTypes, eventTypes);
        AddPair(parts, ApiQuery.PageSize, pageSize?.ToString(CultureInfo.InvariantCulture));
        AddPair(parts, ApiQuery.ContinuationToken, token);
        return string.Join('&', parts);
    }

    public static string ActivityQuery(int? pageSize = null, string? token = null)
    {
        var parts = new List<string>();
        AddPair(parts, ApiQuery.PageSize, pageSize?.ToString(CultureInfo.InvariantCulture));
        AddPair(parts, ApiQuery.ContinuationToken, token);
        return string.Join('&', parts);
    }

    public static Task<HttpResponseMessage> SearchAsync(HttpClient client, string query, CancellationToken cancellationToken) =>
        client.GetAsync($"{ApiRoutes.AdminAudit}?{query}", cancellationToken);

    public static Task<HttpResponseMessage> ExportAsync(HttpClient client, string query, CancellationToken cancellationToken) =>
        client.PostAsync($"{ApiRoutes.AdminAuditExport}?{query}", null, cancellationToken);

    public static async Task<AuditPageDto> SearchPageAsync(HttpClient client, string query, CancellationToken cancellationToken)
    {
        using var response = await SearchAsync(client, query, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<AuditPageDto>(cancellationToken)
            ?? throw new InvalidOperationException("The search response had no body.");
    }

    public static async Task<AuditExportDto> ExportDtoAsync(HttpClient client, string query, CancellationToken cancellationToken)
    {
        using var response = await ExportAsync(client, query, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<AuditExportDto>(cancellationToken)
            ?? throw new InvalidOperationException("The export response had no body.");
    }

    public static Task<HttpResponseMessage> SecretActivityAsync(HttpClient client, Guid secretId, string? query, CancellationToken cancellationToken)
    {
        var route = ApiRoutes.VaultSecretActivity.Replace("{secretId:guid}", secretId.ToString("D"), StringComparison.Ordinal);
        return client.GetAsync(string.IsNullOrEmpty(query) ? route : $"{route}?{query}", cancellationToken);
    }

    public static async Task<SecretActivityPageDto> SecretActivityPageAsync(HttpClient client, Guid secretId, string? query, CancellationToken cancellationToken)
    {
        using var response = await SecretActivityAsync(client, secretId, query, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<SecretActivityPageDto>(cancellationToken)
            ?? throw new InvalidOperationException("The activity response had no body.");
    }

    public static AuditEntry Entry(AuditEventType type, DateTimeOffset occurredAt, Guid? actor = null) => new()
    {
        Id = Guid.NewGuid(),
        EventType = type,
        ActorId = actor ?? TestUsers.User.ObjectId,
        OccurredAt = occurredAt,
    };

    public static async Task AppendAsync(WebApplicationFactory<Program> host, IEnumerable<AuditEntry> entries, CancellationToken cancellationToken)
    {
        var log = host.Services.GetRequiredService<IAuditLog>();
        await Parallel.ForEachAsync(
            entries,
            new ParallelOptions { MaxDegreeOfParallelism = AppendParallelism, CancellationToken = cancellationToken },
            async (entry, token) => await log.AppendAsync(entry, token));
    }

    public static int QueryCount(IEnumerable<RecordedStorageRequest> requests, string table) =>
        requests.Count(request => request.IsEntityQuery && request.Path.Contains("/" + table, StringComparison.Ordinal));

    public static IReadOnlyList<RecordedStorageRequest> AuditTableRequests(IEnumerable<RecordedStorageRequest> requests) =>
        [.. requests.Where(request => request.Path.Contains("/" + TableNames.AuditLog, StringComparison.Ordinal)
            || request.Path.Contains("/" + TableNames.SecretAuditLog, StringComparison.Ordinal))];

    public static WebApplicationFactory<Program> WithRaisedExportLimit(ApiTestFactory factory) =>
        factory.WithWebHostBuilder(builder =>
            builder.UseSetting("VaultRateLimits:AuditExportsPerMinute", RaisedExportsPerMinute.ToString(CultureInfo.InvariantCulture)));

    private static void AddPair(List<string> parts, string name, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            parts.Add($"{name}={Uri.EscapeDataString(value)}");
        }
    }
}
