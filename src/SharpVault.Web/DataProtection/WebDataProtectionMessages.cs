// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Web.DataProtection;

public static class WebDataProtectionMessages
{
    public const string TableServiceUriRequired = "DataProtection:TableServiceUri is required outside the Development environment. Set it to the https service URI of the storage account that holds the DataProtectionKeys table.";

    public const string KeyVaultKeyIdRequired = "DataProtection:KeyVaultKeyId is required outside the Development environment. Set it to the Key Vault key identifier that protects the Data Protection keys.";

    public const string KeyVaultKeyIdWithoutTable = "DataProtection:KeyVaultKeyId requires DataProtection:TableServiceUri.";

    public const string TableServiceUriInvalid = "DataProtection:TableServiceUri must be an absolute https URI with path / and no query, user information or fragment. Connection strings, account keys and SAS tokens are not allowed.";

    public const string KeyVaultKeyIdInvalid = "DataProtection:KeyVaultKeyId must be an absolute https Key Vault key identifier with a /keys/ path and no query, user information or fragment.";

    public const string FriendlyNameInvalid = "The Data Protection key name must be 1 to 128 letters, digits or hyphens.";

    public const string XmlTooLarge = "The Data Protection key XML is longer than the table column allows.";

    public const string XmlMissing = "The Data Protection table row has no key XML.";

    public const string KeyRingNotTableBacked = "The Data Protection key ring is not stored in the DataProtectionKeys table.";

    public const string KeyRingNotEncrypted = "The Data Protection key ring has no Key Vault encryptor.";

    public const string KeyRingRoundTripFailed = "The Data Protection startup probe did not round trip.";

    public const string KeyRingUnavailable = "The Data Protection key ring is unavailable. The Web host cannot start without the shared, protected key ring.";
}
