// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Domain.Audit;
using SharpVault.Dtos.Audit;

namespace SharpVault.UnitTests.Dtos;

public sealed class AuditDtoContractTests
{
    private static readonly string[] OwnerViewForbiddenProperties =
        ["IpAddress", "UserAgent", "Reason", "ReasonCategory", "TransferId", "TargetId", "TargetName"];

    [Fact]
    public void AuditEventTypeDto_MatchesDomainNamesAndValues()
    {
        var domain = Enum.GetValues<AuditEventType>().Select(value => (Name: value.ToString(), Value: (int)value)).OrderBy(item => item.Name, StringComparer.Ordinal);
        var dto = Enum.GetValues<AuditEventTypeDto>().Select(value => (Name: value.ToString(), Value: (int)value)).OrderBy(item => item.Name, StringComparer.Ordinal);

        Assert.Equal(domain, dto);
    }

    [Fact]
    [Trait("Category", "Security")]
    public void SecretActivityDto_HasNoAddressAgentReasonProperties()
    {
        var names = typeof(SecretActivityDto).GetProperties().Select(property => property.Name).ToList();

        Assert.Empty(names.Intersect(OwnerViewForbiddenProperties));
    }
}
