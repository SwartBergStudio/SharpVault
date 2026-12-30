// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using SharpVault.Dtos.Settings;

namespace SharpVault.UI.Shared.Components.Settings;

public sealed class OrganisationSettingsForm
{
    public bool AllowGuests { get; set; }

    public bool OneTimeLinksEnabled { get; set; }

    public string LinkMaxLifetimeText { get; set; } = string.Empty;

    public string TransferRequestLifetimeText { get; set; } = string.Empty;

    public string IdleLockTimeoutText { get; set; } = string.Empty;

    public string ClipboardClearDelayText { get; set; } = string.Empty;

    public void Load(OrganisationSettingsDto settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        AllowGuests = settings.AllowGuests;
        OneTimeLinksEnabled = settings.OneTimeLinksEnabled;
        LinkMaxLifetimeText = Text(settings.OneTimeLinkMaxLifetimeMinutes);
        TransferRequestLifetimeText = Text(settings.TransferRequestLifetimeMinutes);
        IdleLockTimeoutText = Text(settings.IdleLockTimeoutSeconds);
        ClipboardClearDelayText = Text(settings.ClipboardClearSeconds);
    }

    public bool TryBuild(out UpdateOrganisationSettingsRequestDto request)
    {
        var linkParsed = OrganisationSettingsRules.LinkMaxLifetime.TryParse(LinkMaxLifetimeText, out var linkMinutes);
        var transferParsed = OrganisationSettingsRules.TransferRequestLifetime.TryParse(TransferRequestLifetimeText, out var transferMinutes);
        var idleParsed = OrganisationSettingsRules.IdleLockTimeout.TryParse(IdleLockTimeoutText, out var idleSeconds);
        var clipboardParsed = OrganisationSettingsRules.ClipboardClearDelay.TryParse(ClipboardClearDelayText, out var clipboardSeconds);
        request = new UpdateOrganisationSettingsRequestDto
        {
            AllowGuests = AllowGuests,
            OneTimeLinksEnabled = OneTimeLinksEnabled,
            OneTimeLinkMaxLifetimeMinutes = linkMinutes,
            TransferRequestLifetimeMinutes = transferMinutes,
            IdleLockTimeoutSeconds = idleSeconds,
            ClipboardClearSeconds = clipboardSeconds,
        };
        return linkParsed && transferParsed && idleParsed && clipboardParsed;
    }

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
}
