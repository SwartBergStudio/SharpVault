// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Text;

namespace SharpVault.Backup;

public static class BackupMessages
{
    public const string Usage = "Usage: SharpVault.Backup backup --out <directory> | verify --in <directory> | restore --in <directory> --confirm-rollback";

    public static readonly CompositeFormat UnexpectedFailure = CompositeFormat.Parse("The backup tool failed with exception type {0}. No details are printed.");

    public static readonly CompositeFormat StorageFailure = CompositeFormat.Parse("The backup tool failed with exception type {0}. Storage status {1}, error code {2}.");

    public const string Cancelled = "The backup tool was cancelled.";

    public const string Incomplete = "The backup is incomplete and must not be used. It has no manifest, so do not restore from this folder.";

    public const string KeyInvalid = "Backup:Key must be base64 of exactly 32 random bytes. Set the environment variable Backup__Key.";

    public const string UnsafeFileName = "A backup file name is not allowed.";

    public const string UnsafePath = "A backup file path resolves outside its directory.";

    public const string ReparsePoint = "A backup file is a link or reparse point and is refused.";

    public const string IntegrityFailed = "The backup failed its integrity check.";

    public const string UnplannedTable = "A table in the storage table list has no entry in the backup table plan.";

    public const string UnknownTable = "A table in the backup manifest is not in the backup table plan.";

    public const string UnsupportedRowType = "A table holds a property type the backup format does not support.";

    public const string OutputNotEmpty = "The output folder must be new or empty. Nothing was read from storage.";

    public const string FolderMissing = "The backup folder does not exist.";

    public const string StorageRefused = "Table Storage is not configured or its settings are refused. Nothing was read or written.";

    public const string TransferActive = "A transfer is active, so the backup stopped. Try again when transfers have finished.";

    public const string TransferChanged = "A transfer changed during the backup, so the backup stopped.";

    public static readonly CompositeFormat BusyPartitions = CompositeFormat.Parse("{0} vault partitions kept changing while they were copied, so the backup stopped.");

    public const string TooManyKeyIds = "The backup holds more than 1,000 data key ids, which the manifest cannot list.";

    public static readonly CompositeFormat BackupStarted = CompositeFormat.Parse("Backup {0} started at {1:O} UTC.");

    public static readonly CompositeFormat TableSummary = CompositeFormat.Parse("Table {0}: {1} rows in {2} files.");

    public static readonly CompositeFormat FileSummary = CompositeFormat.Parse("  {0}: {1} rows, {2} bytes.");

    public static readonly CompositeFormat BackupCompleted = CompositeFormat.Parse("Backup {0} completed at {1:O} UTC in {2:0.0} seconds. Data key ids: {3}.");

    public static readonly CompositeFormat VerifyStarted = CompositeFormat.Parse("Backup {0} was taken from {1:O} to {2:O} UTC.");

    public static readonly CompositeFormat VerifyPassed = CompositeFormat.Parse("Verification passed in {0:0.0} seconds. The folder holds {1} tables and {2} files.");

    public static readonly CompositeFormat KeyIdsLine = CompositeFormat.Parse("Data key ids: {0}.");

    public const string NoKeyIds = "none";

    public const string RollbackNotConfirmed = "A restore rolls this storage back to the backup. Run it again with --confirm-rollback to write anything. Nothing was written.";

    public const string RollbackWarning = "WARNING: restoring rolls the storage back. Unlocked users, revoked shares and purged secrets come back as they were in the backup. Before you restore, export the audit log of the deployment being replaced for the time after the backup, stop the API and the Web, and empty the Web sign-in key table so that nobody stays signed in. After the restore, apply again every lock, revocation and purge that the exported log lists for that time.";

    public static readonly CompositeFormat RestoreStarted = CompositeFormat.Parse("Restore of backup {0} started at {1:O} UTC.");

    public const string RestoreResumed = "Resuming the unfinished restore of this backup. Rows already written are replaced with the backup's rows.";

    public static readonly CompositeFormat RestoredTable = CompositeFormat.Parse("Restored table {0}: {1} rows.");

    public static readonly CompositeFormat InboxReconciled = CompositeFormat.Parse("ShareInbox reconciled: {0} rows kept, {1} dropped without a grant, {2} added for a grant without a row.");

    public static readonly CompositeFormat RestoreCompleted = CompositeFormat.Parse("Restore {0} completed at {1:O} UTC in {2:0.0} seconds. The API may be started now.");

    public const string AlreadyRestored = "This storage already holds a completed restore. Nothing was written.";

    public const string RestoreAlreadyStarted = "Another restore of this storage has started. Nothing was written.";

    public const string OtherRestoreUnfinished = "An unfinished restore of a different backup is recorded in this storage. Nothing was written. Restore that backup to finish it.";

    public static readonly CompositeFormat TargetNotEmpty = CompositeFormat.Parse("Table {0} in the target holds rows. Restore writes only into empty tables. Nothing was written.");

    public static readonly CompositeFormat RestoreStopped = CompositeFormat.Parse("The restore stopped with exception type {0}. The restore marker stays, so the API will not start. Run restore again with the same backup folder to finish it.");

    public static readonly CompositeFormat RestoredReason = CompositeFormat.Parse("Restored backup {0} taken from {1:O} to {2:O} UTC.");
}
