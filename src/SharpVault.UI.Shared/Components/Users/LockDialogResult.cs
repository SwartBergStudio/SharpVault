// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Dtos.Users;

namespace SharpVault.UI.Shared.Components.Users;

public sealed record LockDialogResult(LockUserRequestDto Request, DateTimeOffset? LockAt);
