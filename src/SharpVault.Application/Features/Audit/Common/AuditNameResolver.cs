// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Common.Interfaces;
using SharpVault.Domain.Audit;

namespace SharpVault.Application.Features.Audit.Common;

public sealed class AuditNameResolver(IUserStore users)
{
    private const string SystemName = "System";
    private const string AnonymousVisitorName = "One-time link visitor";

    public async Task<IReadOnlyDictionary<Guid, string>> ResolveAsync(
        IReadOnlyList<AuditEntry> entries,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var ids = CollectUserIds(entries);
        var names = ids.Count == 0
            ? new Dictionary<Guid, string>()
            : new Dictionary<Guid, string>(await users.GetDisplayNamesAsync(ids, cancellationToken));

        return WithSeededNames(names);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> ResolveDirectoryAsync(CancellationToken cancellationToken)
    {
        var names = new Dictionary<Guid, string>(
            await users.ListDisplayNamesAsync(AuditLimits.DirectoryScanMaxPages, cancellationToken));

        return WithSeededNames(names);
    }

    private static HashSet<Guid> CollectUserIds(IReadOnlyList<AuditEntry> entries)
    {
        var ids = new HashSet<Guid>();
        foreach (var entry in entries)
        {
            AddLookupId(ids, entry.ActorId);
            AddLookupId(ids, entry.OwnerId);
            AddLookupId(ids, entry.RecipientId);
            AddTargetId(ids, entry);
        }

        return ids;
    }

    private static void AddTargetId(HashSet<Guid> ids, AuditEntry entry)
    {
        if (AuditTargets.IsUserTarget(entry.EventType) && Guid.TryParse(entry.TargetId, out var targetId))
        {
            AddLookupId(ids, targetId);
        }
    }

    private static void AddLookupId(HashSet<Guid> ids, Guid? id)
    {
        if (id is { } value && value != AuditActors.System && value != AuditActors.AnonymousLinkRecipient)
        {
            ids.Add(value);
        }
    }

    private static Dictionary<Guid, string> WithSeededNames(Dictionary<Guid, string> names)
    {
        names.TryAdd(AuditActors.System, SystemName);
        names.TryAdd(AuditActors.AnonymousLinkRecipient, AnonymousVisitorName);
        return names;
    }
}
