// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Application.Features.KeyRotation;

public static class KeyRewrapText
{
    public static string Summary(int rewrapped, int conflicts, int unreadable, int skippedOwners, string keyId) =>
        $"Rewrapped {rewrapped} data keys to {keyId}; {conflicts} conflicts, {unreadable} unreadable, {skippedOwners} owners skipped";

    public static string AllUseCurrent(string keyId) => $"All data keys use {keyId}";

    public static string Incomplete(int unreadable) =>
        $"{unreadable} data keys could not be read and still use an older key. Keep every older key version enabled.";
}
