// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

extern alias WebApp;

using System.Xml.Linq;
using Azure.Core;
using Azure.Core.Pipeline;
using Azure.Data.Tables;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Storage;
using SharpVault.IntegrationTests.Support;
using WebApp::SharpVault.Web.DataProtection;

namespace SharpVault.IntegrationTests.DataProtection;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class TableXmlRepositoryTests(ApiTestFactory factory)
{
    private const string KeyVaultDecryptorType = "Azure.Extensions.AspNetCore.DataProtection.Keys.AzureKeyVaultXmlDecryptor, Azure.Extensions.AspNetCore.DataProtection.Keys, Version=1.6.5.0";
    private const string NullDecryptorType = "Microsoft.AspNetCore.DataProtection.XmlEncryption.NullXmlDecryptor, Microsoft.AspNetCore.DataProtection";
    private const string KeyVaultKeyId = "https://sharpvaultdp.vault.azure.net/keys/sharpvault-web-dataprotection";
    private const string KeyVaultPurpose = "SharpVault.Web.Tests.KeyVault";
    private const string DecryptorTypeAttribute = "decryptorType";
    private const string KeyElement = "key";
    private const string RevocationElement = "revocation";

    [Fact]
    public async Task TableXmlRepository_StoreThenGetAll_RoundTrips()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var repository = await RepositoryAsync(requireEncryptedKeys: false, cancellationToken: cancellationToken);
        var key = new XElement(KeyElement, new XAttribute("id", "plain-key"), new XElement("masterKey", "plain-bytes"));
        var revocation = new XElement(RevocationElement, new XAttribute("key", "revoked"));
        repository.StoreElement(key, KeyName());
        repository.StoreElement(revocation, KeyName());

        var stored = repository.GetAllElements().Select(Serialize).Order(StringComparer.Ordinal).ToArray();

        Assert.Equal(new[] { Serialize(key), Serialize(revocation) }.Order(StringComparer.Ordinal).ToArray(), stored);
    }

    [Fact]
    public async Task TableXmlRepository_UnencryptedKeyWhenRequired_Ignored()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var repository = await RepositoryAsync(requireEncryptedKeys: true, cancellationToken: cancellationToken);
        repository.StoreElement(new XElement(KeyElement, new XAttribute("id", "plain-key"), new XElement("masterKey", "plain-bytes")), KeyName());
        repository.StoreElement(new XElement(RevocationElement, new XAttribute("key", "revoked")), KeyName());

        var element = Assert.Single(repository.GetAllElements());

        Assert.Equal(RevocationElement, element.Name.LocalName);
    }

    [Fact]
    public async Task TableXmlRepository_NullDecryptorKeyWhenRequired_Ignored()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var repository = await RepositoryAsync(requireEncryptedKeys: true, cancellationToken: cancellationToken);
        repository.StoreElement(KeyWithDecryptor(NullDecryptorType), KeyName());

        Assert.Empty(repository.GetAllElements());
    }

    [Fact]
    public async Task TableXmlRepository_PlainSecretBesideEncryptedOne_Ignored()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var repository = await RepositoryAsync(requireEncryptedKeys: true, cancellationToken: cancellationToken);
        var key = KeyWithDecryptor(KeyVaultDecryptorType);
        key.Add(new XElement("masterKey", "plain-bytes"));
        repository.StoreElement(key, KeyName());

        Assert.Empty(repository.GetAllElements());
    }

    [Fact]
    public async Task TableXmlRepository_RevocationWhenRequired_Kept()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var repository = await RepositoryAsync(requireEncryptedKeys: true, cancellationToken: cancellationToken);
        repository.StoreElement(new XElement(RevocationElement, new XAttribute("key", "revoked")), KeyName());

        var element = Assert.Single(repository.GetAllElements());

        Assert.Equal(RevocationElement, element.Name.LocalName);
    }

    [Fact]
    public async Task TableXmlRepository_KeyFromTheRealKeyVaultEncryptor_Kept()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var captured = new CapturingXmlRepository();
        var services = new ServiceCollection();
        services.AddDataProtection().ProtectKeysWithAzureKeyVault(new Uri(KeyVaultKeyId), new FakeKeyEncryptionKeyResolver());
        services.Configure<KeyManagementOptions>(options => options.XmlRepository = captured);
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IDataProtectionProvider>().CreateProtector(KeyVaultPurpose).Protect("payload");
        var key = Assert.Single(captured.Elements);
        var repository = await RepositoryAsync(requireEncryptedKeys: true, cancellationToken: cancellationToken);
        repository.StoreElement(key, KeyName());

        var element = Assert.Single(repository.GetAllElements());

        Assert.Equal(Serialize(key), Serialize(element));
    }

    [Fact]
    public async Task DataProtectionRepository_Queries_AllHavePartitionKey()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var recorder = new StorageRequestRecorder();
        var repository = await RepositoryAsync(requireEncryptedKeys: false, cancellationToken: cancellationToken, recorder: recorder);
        repository.StoreElement(new XElement(RevocationElement, new XAttribute("key", "revoked")), KeyName());
        recorder.Clear();

        repository.GetAllElements();

        Assert.Contains(recorder.Requests, request => request.IsEntityQuery);
        Assert.Empty(recorder.QueriesWithoutPartitionKey());
    }

    private async Task<TableXmlRepository> RepositoryAsync(bool requireEncryptedKeys, CancellationToken cancellationToken, StorageRequestRecorder? recorder = null)
    {
        await factory.ResetStorageAsync(cancellationToken);
        var options = new TableClientOptions();
        if (recorder is not null)
        {
            options.AddPolicy(recorder, HttpPipelinePosition.PerCall);
        }

        var table = new TableClient(factory.AzuriteConnectionString, TableNames.DataProtectionKeys, options);
        return new TableXmlRepository(table, requireEncryptedKeys, NullLogger<TableXmlRepository>.Instance);
    }

    private static XElement KeyWithDecryptor(string decryptorType) =>
        new(KeyElement, new XAttribute("id", "encrypted-key"), new XElement("encryptedSecret", new XAttribute(DecryptorTypeAttribute, decryptorType), "cipher"));

    private static string KeyName() => "key-" + Guid.NewGuid().ToString("D");

    private static string Serialize(XElement element) => element.ToString(SaveOptions.DisableFormatting);

    private sealed class CapturingXmlRepository : IXmlRepository
    {
        private readonly List<XElement> _elements = [];

        public IReadOnlyList<XElement> Elements => _elements;

        public IReadOnlyCollection<XElement> GetAllElements() => _elements;

        public void StoreElement(XElement element, string friendlyName) => _elements.Add(element);
    }
}
