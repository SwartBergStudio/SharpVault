// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Domain.Audit;
using SharpVault.IntegrationTests.ApiTests.Sharing;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;

namespace SharpVault.IntegrationTests.ApiTests.Audit;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class AuditReadPathTests(ApiTestFactory factory) : SharingFunctionalTestBase(factory)
{
    private static readonly string[] ReadPrefixes = ["Search", "ListFor", "Get", "List"];

    [Fact]
    public void AuditLogReader_HasOnlyReadMethods()
    {
        var reader = Factory.Services.GetRequiredService<IAuditLogReader>();

        var writeLike = reader.GetType()
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => !method.IsSpecialName)
            .Where(method => !ReadPrefixes.Any(prefix => method.Name.StartsWith(prefix, StringComparison.Ordinal)))
            .Select(method => method.Name)
            .ToList();

        Assert.Empty(writeLike);
        Assert.DoesNotContain(typeof(IAuditLog), typeof(IAuditLogReader).GetInterfaces());
    }

    [Fact]
    public async Task AuditReads_IssueOnlyGetStorageRequests()
    {
        await WarmUpAsync(Owner);
        var secret = await NewSecretAsync();
        await OwnerRevealValueAsync(secret.Id);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        using var admin = ClientFor(TestUsers.Admin);
        await admin.GetAsync(MePath, Token);
        StorageRequests.Clear();

        await AuditApi.SearchPageAsync(admin, AuditApi.Query(today.AddDays(-6), today), Token);
        await AuditApi.SecretActivityPageAsync(ClientFor(Owner), secret.Id, null, Token);

        var auditRequests = AuditApi.AuditTableRequests(StorageRequests.Requests);
        Assert.NotEmpty(auditRequests);
        Assert.All(auditRequests, request => Assert.Equal("GET", request.Method));
    }
}
