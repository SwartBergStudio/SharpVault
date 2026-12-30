// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Mediator;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.Settings.Common;
using SharpVault.Dtos.Users;

namespace SharpVault.Application.Features.Users.Queries;

public sealed record GetCurrentUserQuery : IRequest<Result<CurrentUserDto>>;

public sealed class GetCurrentUserQueryHandler(ICurrentUser currentUser, ISettingsProvider settings)
    : IRequestHandler<GetCurrentUserQuery, Result<CurrentUserDto>>
{
    public async Task<Result<CurrentUserDto>> Handle(GetCurrentUserQuery request, CancellationToken cancellationToken)
    {
        var current = await settings.GetAsync(cancellationToken);
        var dto = new CurrentUserDto
        {
            UserId = currentUser.UserId,
            DisplayName = currentUser.DisplayName,
            IsAdmin = currentUser.IsAdmin,
            IdleLockTimeoutSeconds = SettingsDtoFactory.WholeSeconds(current.StoredIdleLockTimeout),
            ClipboardClearSeconds = SettingsDtoFactory.WholeSeconds(current.StoredClipboardClearDelay),
        };
        return Result<CurrentUserDto>.Success(dto);
    }
}
