// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using Mediator;
using Microsoft.AspNetCore.Mvc;
using SharpVault.Api.Endpoints.Vault;
using SharpVault.Api.Errors;
using SharpVault.Api.RateLimiting;
using SharpVault.Api.Security;
using SharpVault.Application.Features.Audit.Commands;
using SharpVault.Application.Features.Audit.Common;
using SharpVault.Application.Features.Audit.Queries;
using SharpVault.Dtos;
using SharpVault.Dtos.Audit;

namespace SharpVault.Api.Endpoints;

public static class AdminAuditEndpoints
{
    private const int UnparsedPageSize = 0;

    public static IEndpointRouteBuilder MapAdminAuditEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(string.Empty)
            .RequireAuthorization(Policies.Admin)
            .WithTags("Admin audit");

        group.MapGet(ApiRoutes.AdminAudit, SearchAsync)
            .RequireRateLimiting(RateLimitPolicies.AuditSearch)
            .WithName("AdminAudit_Search")
            .WithSummary("Search the audit log.")
            .WithDescription("Returns a page of audit entries for a UTC date range, optionally filtered by user and up to five event types. Entries carry ids and user names, never secret names or values. Searches are not audited.")
            .Produces<AuditPageDto>()
            .ProducesVaultProblems(itemRoute: false);

        group.MapPost(ApiRoutes.AdminAuditExport, ExportAsync)
            .RequireRateLimiting(RateLimitPolicies.AuditExport)
            .WithName("AdminAudit_Export")
            .WithSummary("Export the audit log as CSV.")
            .WithDescription("Writes an audit entry for the export, then returns up to 5,000 rows of the date range as CSV. The filters are query parameters and the body is empty. IsTruncated is set when more rows exist.")
            .Produces<AuditExportDto>()
            .ProducesVaultProblems(itemRoute: false)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        return app;
    }

    private static async Task<IResult> SearchAsync(
        [FromQuery(Name = ApiQuery.From)] string? from,
        [FromQuery(Name = ApiQuery.To)] string? to,
        [FromQuery(Name = ApiQuery.UserId)] string? userId,
        [FromQuery(Name = ApiQuery.EventTypes)] string? eventTypes,
        [FromQuery(Name = ApiQuery.PageSize)] string? pageSize,
        [FromQuery(Name = ApiQuery.ContinuationToken)] string? continuationToken,
        IMediator mediator,
        CancellationToken cancellationToken)
    {
        var size = TryParsePageSize(pageSize, out var parsed) ? parsed : UnparsedPageSize;
        var query = new SearchAuditLogQuery(from, to, userId, eventTypes, size, continuationToken);
        var result = await mediator.Send(query, cancellationToken);
        return result.ToHttpResult();
    }

    private static async Task<IResult> ExportAsync(
        [FromQuery(Name = ApiQuery.From)] string? from,
        [FromQuery(Name = ApiQuery.To)] string? to,
        [FromQuery(Name = ApiQuery.UserId)] string? userId,
        [FromQuery(Name = ApiQuery.EventTypes)] string? eventTypes,
        IMediator mediator,
        CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new ExportAuditLogCommand(from, to, userId, eventTypes), cancellationToken);
        return result.ToHttpResult();
    }

    private static bool TryParsePageSize(string? value, out int size)
    {
        if (value is null)
        {
            size = AuditLimits.DefaultPageSize;
            return true;
        }

        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out size);
    }
}
