// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Application.Common.Diagnostics;

public enum BackgroundJobNames
{
    RecycleBinPurge = 1,
    TransferJobs = 2,
    OneTimeLinkPurge = 3,
    ScheduledLocks = 4,
    DataKeyRewrap = 5,
    SessionRevocationPurge = 6,
    RevealCounterPurge = 7,
}
