// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Domain.Audit;

namespace SharpVault.Application.Common.Models;

public sealed record AuditSearchPage(IReadOnlyList<AuditEntry> Entries, AuditCursor? Next, int StorageCalls);
