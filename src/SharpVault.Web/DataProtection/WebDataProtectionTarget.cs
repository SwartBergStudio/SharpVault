// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Web.DataProtection;

public sealed record WebDataProtectionTarget(Uri? TableServiceUri, Uri? KeyVaultKeyId);
