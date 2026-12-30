// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Backup.Errors;

public sealed class BackupIncompleteException(Exception cause) : Exception(BackupMessages.Incomplete, cause);
