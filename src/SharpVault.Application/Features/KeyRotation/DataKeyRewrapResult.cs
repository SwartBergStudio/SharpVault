// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Application.Features.KeyRotation;

public sealed record DataKeyRewrapResult(DataKeyRewrapOutcome Outcome, int Rewrapped, int Conflicts, int Unreadable, int SkippedOwners)
{
    public static DataKeyRewrapResult Of(DataKeyRewrapOutcome outcome) => new(outcome, 0, 0, 0, 0);
}
