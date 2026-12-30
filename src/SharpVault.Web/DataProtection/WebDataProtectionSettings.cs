// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Web.DataProtection;

public static class WebDataProtectionSettings
{
    public const string TableServiceUriKey = "DataProtection:TableServiceUri";
    public const string KeyVaultKeyIdKey = "DataProtection:KeyVaultKeyId";
    public const string ApplicationName = "SharpVault.Web";
    public const string TableName = "DataProtectionKeys";
    public const string PartitionKey = "keys";
    public const string XmlColumn = "Xml";
    public const string StartupCheckPurpose = "SharpVault.Web.StartupCheck";
    public const int MaxXmlLength = 30_000;
}
