// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Backup.Export;

public sealed record TransferJobStatus(string RowKey, string State, bool CleanupPending);
