// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Text.RegularExpressions;
using System.Xml.Linq;
using Azure.Data.Tables;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.Logging;

namespace SharpVault.Web.DataProtection;

public sealed partial class TableXmlRepository(TableClient table, bool requireEncryptedKeys, ILogger<TableXmlRepository> logger) : IXmlRepository
{
    private const string KeyElementName = "key";
    private const string EncryptedSecretElementName = "encryptedSecret";
    private const string PlainSecretElementName = "masterKey";
    private const string DecryptorTypeAttributeName = "decryptorType";
    private const string KeyVaultDecryptorTypePrefix = "Azure.Extensions.AspNetCore.DataProtection.Keys.AzureKeyVaultXmlDecryptor,";
    private const string IdAttributeName = "id";

    public IReadOnlyCollection<XElement> GetAllElements()
    {
        var filter = TableClient.CreateQueryFilter($"PartitionKey eq {WebDataProtectionSettings.PartitionKey}");
        var elements = new List<XElement>();
        foreach (var entity in table.Query<TableEntity>(filter, select: [WebDataProtectionSettings.XmlColumn]))
        {
            var element = XElement.Parse(entity.GetString(WebDataProtectionSettings.XmlColumn) ?? throw new InvalidOperationException(WebDataProtectionMessages.XmlMissing));
            if (requireEncryptedKeys && IsUnencryptedKey(element))
            {
                LogUnencryptedKeyIgnored(logger, element.Attribute(IdAttributeName)?.Value ?? string.Empty);
                continue;
            }

            elements.Add(element);
        }

        return elements;
    }

    public void StoreElement(XElement element, string friendlyName)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(friendlyName);

        if (!FriendlyNamePattern().IsMatch(friendlyName))
        {
            throw new ArgumentException(WebDataProtectionMessages.FriendlyNameInvalid, nameof(friendlyName));
        }

        var xml = element.ToString(SaveOptions.DisableFormatting);
        if (xml.Length > WebDataProtectionSettings.MaxXmlLength)
        {
            throw new ArgumentException(WebDataProtectionMessages.XmlTooLarge, nameof(element));
        }

        table.AddEntity(new TableEntity(WebDataProtectionSettings.PartitionKey, friendlyName)
        {
            [WebDataProtectionSettings.XmlColumn] = xml,
        });
    }

    private static bool IsUnencryptedKey(XElement element) =>
        element.Name.LocalName == KeyElementName && !IsProtectedByKeyVault(element);

    private static bool IsProtectedByKeyVault(XElement key)
    {
        var encryptedSecrets = key.Descendants().Where(descendant => descendant.Name.LocalName == EncryptedSecretElementName).ToList();
        return encryptedSecrets.Count > 0
            && encryptedSecrets.All(UsesKeyVaultDecryptor)
            && !key.Descendants().Any(descendant => descendant.Name.LocalName == PlainSecretElementName);
    }

    private static bool UsesKeyVaultDecryptor(XElement encryptedSecret) =>
        encryptedSecret.Attribute(DecryptorTypeAttributeName)?.Value.StartsWith(KeyVaultDecryptorTypePrefix, StringComparison.Ordinal) == true;

    [GeneratedRegex(@"^[A-Za-z0-9-]{1,128}\z")]
    private static partial Regex FriendlyNamePattern();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignored an unencrypted Data Protection key {KeyId} because encrypted keys are required")]
    private static partial void LogUnencryptedKeyIgnored(ILogger logger, string keyId);
}
