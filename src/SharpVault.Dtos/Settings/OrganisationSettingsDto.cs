// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Dtos.Settings;

public sealed class OrganisationSettingsDto
{
    public bool AllowGuests { get; set; }

    public bool OneTimeLinksEnabled { get; set; }

    public bool OneTimeLinksAvailable { get; set; }

    public int OneTimeLinkMaxLifetimeMinutes { get; set; }

    public int TransferRequestLifetimeMinutes { get; set; }

    public int IdleLockTimeoutSeconds { get; set; }

    public int ClipboardClearSeconds { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }

    public Guid? UpdatedBy { get; set; }

    public string ConcurrencyToken { get; set; } = string.Empty;
}
