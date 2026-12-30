// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Application.Common.Diagnostics;

public static class BackgroundJobNamesExtensions
{
    private const string UnknownJobTag = "unknown";

    public static string ToTag(this BackgroundJobNames job) => job switch
    {
        BackgroundJobNames.RecycleBinPurge => "recycle-bin-purge",
        BackgroundJobNames.TransferJobs => "transfer-jobs",
        BackgroundJobNames.OneTimeLinkPurge => "one-time-link-purge",
        BackgroundJobNames.ScheduledLocks => "scheduled-locks",
        BackgroundJobNames.DataKeyRewrap => "data-key-rewrap",
        BackgroundJobNames.SessionRevocationPurge => "session-revocation-purge",
        BackgroundJobNames.RevealCounterPurge => "reveal-counter-purge",
        _ => UnknownJobTag,
    };
}
