// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using NSubstitute;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Features.Audit.Common;
using SharpVault.Domain.Audit;

namespace SharpVault.UnitTests.Application.Audit;

public sealed class AuditNameResolverTests
{
    [Fact]
    public async Task ResolveAsync_SeedsSystemAndVisitor_LooksUpOnlyUserIds()
    {
        var users = Substitute.For<IUserStore>();
        var actor = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var target = Guid.NewGuid();
        var folderTarget = Guid.NewGuid();
        var scheduledTarget = Guid.NewGuid();
        var expected = new HashSet<Guid> { actor, owner, target, scheduledTarget };
        users.GetDisplayNamesAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.ToHashSet().SetEquals(expected)), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>
            {
                [actor] = "Ada",
                [owner] = "Grace",
                [target] = "Linus",
            }));
        var entries = new List<AuditEntry>
        {
            new() { EventType = AuditEventType.SecretCreated, ActorId = actor, OwnerId = owner, TargetId = Guid.NewGuid().ToString("D"), OccurredAt = DateTimeOffset.UtcNow },
            new() { EventType = AuditEventType.UserLocked, ActorId = AuditActors.System, TargetId = target.ToString("D"), OccurredAt = DateTimeOffset.UtcNow },
            new() { EventType = AuditEventType.UserLockScheduled, ActorId = actor, TargetId = scheduledTarget.ToString("D"), OccurredAt = DateTimeOffset.UtcNow },
            new() { EventType = AuditEventType.SecretShared, ActorId = actor, RecipientId = AuditActors.AnonymousLinkRecipient, TargetId = folderTarget.ToString("D"), OccurredAt = DateTimeOffset.UtcNow },
        };
        var resolver = new AuditNameResolver(users);

        var names = await resolver.ResolveAsync(entries, TestContext.Current.CancellationToken);

        await users.Received(1).GetDisplayNamesAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.ToHashSet().SetEquals(expected)), Arg.Any<CancellationToken>());
        Assert.Equal("System", names[AuditActors.System]);
        Assert.Equal("One-time link visitor", names[AuditActors.AnonymousLinkRecipient]);
        Assert.Equal("Ada", names[actor]);
        Assert.False(names.ContainsKey(folderTarget));
    }
}
