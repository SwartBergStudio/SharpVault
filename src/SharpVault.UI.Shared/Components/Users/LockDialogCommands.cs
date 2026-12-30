// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Dtos.Users;
using SharpVault.UI.Shared.Services;
using SharpVault.UI.Shared.Services.Clients;

namespace SharpVault.UI.Shared.Components.Users;

public static class LockDialogCommands
{
    public static Task<ApiResponse<UserSummaryDto>> LockOrScheduleAsync(
        this IAdminUsersApiClient client,
        Guid userId,
        LockDialogResult result,
        CancellationToken cancellationToken) =>
        result.LockAt is { } lockAt
            ? client.ScheduleLockAsync(userId, ToScheduleRequest(result.Request, lockAt), cancellationToken)
            : client.LockAsync(userId, result.Request, cancellationToken);

    private static ScheduleLockRequestDto ToScheduleRequest(LockUserRequestDto request, DateTimeOffset lockAt) => new()
    {
        Category = request.Category,
        Reason = request.Reason,
        LockAt = lockAt,
    };
}
