// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Web.Security;

/// <summary>
/// Keeps the access token of the first revoke attempt in memory for its retries. Signing out of Entra removes
/// the user from the token cache, so a later attempt cannot get a new one.
/// </summary>
public sealed class HeldAccessToken
{
    public string? Value { get; set; }
}
