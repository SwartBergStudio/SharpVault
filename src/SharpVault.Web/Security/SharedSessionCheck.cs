// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Web.Security;

public sealed record SharedSessionCheck(SharedSessionState State, TimeSpan? IdleLockTimeout)
{
    public static SharedSessionCheck Unknown { get; } = new(SharedSessionState.Unknown, null);
}
