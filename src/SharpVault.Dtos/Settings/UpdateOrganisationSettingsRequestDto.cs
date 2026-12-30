// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace SharpVault.Dtos.Settings;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateOrganisationSettingsRequestDto
{
    public bool AllowGuests { get; set; }

    public bool OneTimeLinksEnabled { get; set; }

    public int OneTimeLinkMaxLifetimeMinutes { get; set; }

    public int TransferRequestLifetimeMinutes { get; set; }

    public int IdleLockTimeoutSeconds { get; set; }

    public int ClipboardClearSeconds { get; set; }
}
