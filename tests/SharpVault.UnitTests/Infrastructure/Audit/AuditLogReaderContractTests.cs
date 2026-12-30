// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Reflection;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Infrastructure.Audit;

namespace SharpVault.UnitTests.Infrastructure.Audit;

public sealed class AuditLogReaderContractTests
{
    private const BindingFlags InstancePublic = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    [Fact]
    [Trait("Category", "Security")]
    public void AuditLogReader_HasOnlyReadMethods()
    {
        var readerMethods = typeof(TableAuditLogReader).GetMethods(InstancePublic)
            .Where(method => !method.IsSpecialName)
            .Select(method => method.Name)
            .Order(StringComparer.Ordinal);

        Assert.Equal(["ListForSecretAsync", "SearchAsync"], readerMethods);
        Assert.All(typeof(IAuditLogReader).GetMethods(), method => Assert.True(method.Name.StartsWith("Search", StringComparison.Ordinal) || method.Name.StartsWith("ListFor", StringComparison.Ordinal)));
        Assert.Empty(typeof(IAuditLogReader).GetInterfaces());
    }
}
