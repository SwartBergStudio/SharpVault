// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Application.Features.Settings.Common;

public static class SettingsMessages
{
    public const string FieldRangeFormat = "{0} must be between {1} and {2}.";

    public const string CannotBlockOwnGuestAccess = "A guest administrator cannot block guest access, because that would lock them out.";

    public const string LinksNeedGatewayKey = "One-time links cannot be enabled until the web gateway key is configured.";

    public const string InvalidConcurrencyToken = "ConcurrencyToken is not valid.";

    public const string MissingWrittenETag = "The organisation settings were written but the store returned no ETag.";
}
