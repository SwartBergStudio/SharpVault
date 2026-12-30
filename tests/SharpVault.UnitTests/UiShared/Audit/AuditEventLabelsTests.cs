// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Dtos.Audit;
using SharpVault.UI.Shared.Components.Audit;

namespace SharpVault.UnitTests.UiShared.Audit;

public sealed class AuditEventLabelsTests
{
    [Fact]
    public void For_EveryEventType_HasANonEmptyLabel()
    {
        foreach (var eventType in Enum.GetValues<AuditEventTypeDto>())
        {
            Assert.False(string.IsNullOrWhiteSpace(AuditEventLabels.For(eventType)), $"{eventType} has no label.");
        }
    }
}
