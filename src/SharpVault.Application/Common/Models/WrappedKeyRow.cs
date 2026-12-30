// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Domain.Encryption;

namespace SharpVault.Application.Common.Models;

public sealed record WrappedKeyRow(WrappedKeyRowKind Kind, Guid? ItemId, WrappedDataKey Key, string ETag);
