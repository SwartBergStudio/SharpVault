// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Backup;

public sealed class BackupArguments
{
    public const string BackupCommandName = "backup";
    public const string VerifyCommandName = "verify";
    public const string RestoreCommandName = "restore";
    public const string OutputOption = "--out";
    public const string InputOption = "--in";
    public const string ConfirmRollbackOption = "--confirm-rollback";
    private const string OptionPrefix = "--";

    public required string Command { get; init; }

    public required string Directory { get; init; }

    public bool ConfirmRollback { get; init; }

    public static BackupArguments? Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (args.Count == 0)
        {
            return null;
        }

        var command = args[0];
        var option = OptionFor(command);
        if (option is null)
        {
            return null;
        }

        string? directory = null;
        var confirmRollback = false;
        for (var index = 1; index < args.Count; index++)
        {
            if (args[index] == ConfirmRollbackOption && command == RestoreCommandName && !confirmRollback)
            {
                confirmRollback = true;
                continue;
            }

            if (args[index] != option || directory is not null || index + 1 >= args.Count)
            {
                return null;
            }

            var value = args[++index];
            if (string.IsNullOrWhiteSpace(value) || value.StartsWith(OptionPrefix, StringComparison.Ordinal))
            {
                return null;
            }

            directory = value;
        }

        return directory is null
            ? null
            : new BackupArguments { Command = command, Directory = directory, ConfirmRollback = confirmRollback };
    }

    private static string? OptionFor(string command) => command switch
    {
        BackupCommandName => OutputOption,
        VerifyCommandName or RestoreCommandName => InputOption,
        _ => null,
    };
}
