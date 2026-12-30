// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Security.Cryptography;
using Azure;
using Azure.Data.Tables;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SharpVault.Backup.Export;
using SharpVault.Backup.Crypto;
using SharpVault.Backup.Errors;
using SharpVault.Backup.Files;
using SharpVault.Backup.Format;
using SharpVault.Backup.Hosting;
using SharpVault.Backup.Options;
using SharpVault.Backup.Restore;
using SharpVault.Backup.Verify;

namespace SharpVault.Backup;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };

        try
        {
            return await RunAsync(args, cancellation.Token);
        }
        catch (BackupRefusedException exception)
        {
            return Report(BackupExitCodes.Refused, exception.Message);
        }
        catch (OptionsValidationException)
        {
            return Report(BackupExitCodes.Refused, BackupMessages.KeyInvalid);
        }
        catch (BackupIntegrityException)
        {
            return Report(BackupExitCodes.Failed, BackupMessages.IntegrityFailed);
        }
        catch (BackupIncompleteException exception)
        {
            return Report(BackupExitCodes.Failed, BackupMessages.Incomplete, Describe(exception.InnerException));
        }
        catch (OperationCanceledException)
        {
            return Report(BackupExitCodes.Failed, BackupMessages.Cancelled);
        }
        catch (BackupFailedException exception)
        {
            return Report(BackupExitCodes.Failed, exception.Message);
        }
        catch (Exception exception)
        {
            return Report(BackupExitCodes.Failed, Describe(exception));
        }
    }

    private static async Task<int> RunAsync(string[] args, CancellationToken cancellationToken)
    {
        var arguments = BackupArguments.Parse(args);
        if (arguments is null)
        {
            return Report(BackupExitCodes.Usage, BackupMessages.Usage);
        }

        TablePlan.EnsureEveryTableIsPlanned();

        var command = arguments.Command;
        if (command == BackupArguments.BackupCommandName)
        {
            BackupPaths.RequireNewOrEmptyOutput(arguments.Directory);
        }

        using var host = BuildHost(command != BackupArguments.VerifyCommandName);
        var masterKey = BackupKeyText.Decode(host.Services.GetRequiredService<IOptions<BackupKeyOptions>>().Value.Key ?? string.Empty);
        try
        {
            await RunCommandAsync(command, arguments, host, masterKey, cancellationToken);
            return BackupExitCodes.Done;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(masterKey);
        }
    }

    private static async Task RunCommandAsync(string command, BackupArguments arguments, IHost host, byte[] masterKey, CancellationToken cancellationToken)
    {
        switch (command)
        {
            case BackupArguments.BackupCommandName:
                var directory = BackupPaths.PrepareOutputDirectory(arguments.Directory);
                await new BackupCommand(ResolveTableService(host)).RunAsync(directory, masterKey, cancellationToken);
                break;
            case BackupArguments.RestoreCommandName:
                await new RestoreCommand(ResolveTableService(host)).RunAsync(arguments.Directory, masterKey, arguments.ConfirmRollback, cancellationToken);
                break;
            default:
                VerifyCommand.Run(arguments.Directory, masterKey, cancellationToken);
                break;
        }
    }

    private static IHost BuildHost(bool includeTableStorage)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.Logging.AddFilter("Azure", LogLevel.Error);
        builder.AddBackupKey();
        if (!includeTableStorage)
        {
            return builder.Build();
        }

        try
        {
            builder.AddBackupTableStorage();
            return builder.Build();
        }
        catch (InvalidOperationException)
        {
            throw new BackupRefusedException(BackupMessages.StorageRefused);
        }
    }

    private static TableServiceClient ResolveTableService(IHost host)
    {
        try
        {
            return host.Services.GetRequiredService<TableServiceClient>();
        }
        catch (InvalidOperationException)
        {
            throw new BackupRefusedException(BackupMessages.StorageRefused);
        }
    }

    private static string Describe(Exception? exception) => exception switch
    {
        null => string.Format(CultureInfo.InvariantCulture, BackupMessages.UnexpectedFailure, nameof(Exception)),
        BackupFailedException or BackupRefusedException => exception.Message,
        OperationCanceledException => BackupMessages.Cancelled,
        RequestFailedException failure => string.Format(
            CultureInfo.InvariantCulture,
            BackupMessages.StorageFailure,
            failure.GetType().FullName,
            failure.Status,
            failure.ErrorCode),
        _ => string.Format(CultureInfo.InvariantCulture, BackupMessages.UnexpectedFailure, exception.GetType().FullName),
    };

    private static int Report(int exitCode, params string[] lines)
    {
        foreach (var line in lines)
        {
            Console.Error.WriteLine(line);
        }

        return exitCode;
    }
}
