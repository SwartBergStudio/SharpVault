// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Mediator;
using Microsoft.Extensions.Logging;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.Settings.Common;
using SharpVault.Application.Features.Users.Common;
using SharpVault.Dtos.Settings;

namespace SharpVault.Application.Features.Settings.Queries;

public sealed record GetOrganisationSettingsQuery : IRequest<Result<OrganisationSettingsDto>>;

public sealed class GetOrganisationSettingsQueryHandler(
    AdminActorGuard guard,
    ISettingsStore store,
    ConfiguredSettingsDefaults defaults,
    IOneTimeLinkAvailability availability,
    ILogger<GetOrganisationSettingsQueryHandler> logger)
    : IRequestHandler<GetOrganisationSettingsQuery, Result<OrganisationSettingsDto>>
{
    public async Task<Result<OrganisationSettingsDto>> Handle(GetOrganisationSettingsQuery request, CancellationToken cancellationToken)
    {
        if (await guard.RequireAsync(cancellationToken) is null)
        {
            return Result<OrganisationSettingsDto>.Forbidden();
        }

        var stored = await store.GetAsync(cancellationToken);
        var effective = SettingsResolver.Resolve(stored?.Value, defaults.Current(), logger);
        return Result<OrganisationSettingsDto>.Success(SettingsDtoFactory.Create(effective, stored, availability.IsAvailable));
    }
}
