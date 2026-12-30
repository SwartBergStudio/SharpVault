// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Mediator;
using Microsoft.AspNetCore.Mvc;
using SharpVault.Api.Endpoints.Vault;
using SharpVault.Api.Errors;
using SharpVault.Api.RateLimiting;
using SharpVault.Api.Security;
using SharpVault.Application.Features.Settings.Commands;
using SharpVault.Application.Features.Settings.Queries;
using SharpVault.Dtos;
using SharpVault.Dtos.Settings;

namespace SharpVault.Api.Endpoints;

public static class AdminSettingsEndpoints
{
    public static IEndpointRouteBuilder MapAdminSettingsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(string.Empty)
            .RequireAuthorization(Policies.Admin)
            .WithTags("Admin settings");

        group.MapGet(ApiRoutes.AdminSettings, GetSettingsAsync)
            .RequireRateLimiting(RateLimitPolicies.AdminActions)
            .WithName("AdminSettings_Get")
            .WithSummary("Get the organisation settings.")
            .WithDescription("Returns the organisation settings in effect, with the concurrency token for the next save. Administrators only.")
            .Produces<OrganisationSettingsDto>()
            .ProducesVaultProblems(itemRoute: false);

        group.MapPut(ApiRoutes.AdminSettings, UpdateSettingsAsync)
            .RequireRateLimiting(RateLimitPolicies.AdminActions)
            .WithName("AdminSettings_Update")
            .WithSummary("Replace the organisation settings.")
            .WithDescription("Replaces all six organisation settings. The If-Match header carries the concurrency token from the last read. A change is audited with the old and new values.")
            .Produces<OrganisationSettingsDto>()
            .ProducesVaultProblems(itemRoute: false, concurrent: true);

        return app;
    }

    private static async Task<IResult> GetSettingsAsync(IMediator mediator, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new GetOrganisationSettingsQuery(), cancellationToken);
        return result.ToHttpResult();
    }

    private static async Task<IResult> UpdateSettingsAsync(
        [FromHeader(Name = VaultHeaders.IfMatch)] string? ifMatch,
        [FromBody] UpdateOrganisationSettingsRequestDto body,
        IMediator mediator,
        CancellationToken cancellationToken)
    {
        var command = new UpdateOrganisationSettingsCommand(
            ifMatch ?? string.Empty,
            body.AllowGuests,
            body.OneTimeLinksEnabled,
            body.OneTimeLinkMaxLifetimeMinutes,
            body.TransferRequestLifetimeMinutes,
            body.IdleLockTimeoutSeconds,
            body.ClipboardClearSeconds);
        var result = await mediator.Send(command, cancellationToken);
        return result.ToHttpResult();
    }
}
