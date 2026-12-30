// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace SharpVault.Dtos.Users;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ScheduleLockRequestDto
{
    public ReasonCategoryDto Category { get; set; }

    public string Reason { get; set; } = string.Empty;

    public DateTimeOffset LockAt { get; set; }
}
