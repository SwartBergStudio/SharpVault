// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

extern alias WebApp;

using System.Xml.Linq;
using Azure.Data.Tables;
using Microsoft.Extensions.Logging.Abstractions;
using WebApp::SharpVault.Web.DataProtection;

namespace SharpVault.UnitTests.Web.DataProtection;

[Trait("Category", "Security")]
public sealed class TableXmlRepositoryValidationTests
{
    private const string ValidFriendlyName = "key-validname";
    private const int OverlongFriendlyNameLength = 129;
    private const int OverlongXmlLength = 30_001;
    private const string UnreachableConnectionString = "DefaultEndpointsProtocol=https;AccountName=devstoreaccount1;AccountKey=AQ==;TableEndpoint=https://127.0.0.1:1/devstoreaccount1;";

    public static TheoryData<string, int, string, string> Rows() => new()
    {
        { string.Empty, 1, WebDataProtectionMessages.FriendlyNameInvalid, "friendlyName" },
        { "bad_name", 1, WebDataProtectionMessages.FriendlyNameInvalid, "friendlyName" },
        { "has/slash", 1, WebDataProtectionMessages.FriendlyNameInvalid, "friendlyName" },
        { new string('a', OverlongFriendlyNameLength), 1, WebDataProtectionMessages.FriendlyNameInvalid, "friendlyName" },
        { ValidFriendlyName, OverlongXmlLength, WebDataProtectionMessages.XmlTooLarge, "element" },
    };

    [Theory]
    [MemberData(nameof(Rows))]
    public void TableXmlRepository_FriendlyNameOrSizeInvalid_Throws(string friendlyName, int xmlLength, string expectedMessage, string expectedParameter)
    {
        var table = new TableClient(UnreachableConnectionString, WebDataProtectionSettings.TableName);
        var repository = new TableXmlRepository(table, requireEncryptedKeys: true, NullLogger<TableXmlRepository>.Instance);
        var element = new XElement("key", new string('x', xmlLength));

        var exception = Assert.Throws<ArgumentException>(() => repository.StoreElement(element, friendlyName));

        Assert.StartsWith(expectedMessage, exception.Message, StringComparison.Ordinal);
        Assert.Equal(expectedParameter, exception.ParamName);
    }
}
