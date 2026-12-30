// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Diagnostics;

namespace SharpVault.IntegrationTests.DataBackup.Support;

public static class BackupToolProcess
{
    public const string ConnectionStringVariable = "ConnectionStrings__tables";
    public const string KeyVariable = "Backup__Key";
    public const string DotnetEnvironmentVariable = "DOTNET_ENVIRONMENT";
    public const string DevelopmentEnvironment = "Development";
    public const string BackupVerb = "backup";
    public const string VerifyVerb = "verify";
    public const string RestoreVerb = "restore";
    public const string ConfirmRollbackOption = "--confirm-rollback";
    public const string OutputOption = "--out";
    public const string InputOption = "--in";

    private const string ProjectName = "SharpVault.Backup";
    private const string SolutionFileName = "SharpVault.slnx";
    private const string WindowsExtension = ".exe";

    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(120);

    public static async Task<BackupToolRun> RunAsync(
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string?> environment,
        TimeSpan timeout)
    {
        var executable = ToolPath();
        Assert.True(File.Exists(executable), "The backup tool build output is missing: " + executable);

        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        foreach (var (name, value) in environment)
        {
            info.Environment[name] = value;
        }

        using var process = Process.Start(info) ?? throw new InvalidOperationException("The backup tool did not start.");
        var standardOutput = process.StandardOutput.ReadToEndAsync();
        var standardError = process.StandardError.ReadToEndAsync();
        using var deadline = new CancellationTokenSource(timeout);
        try
        {
            await process.WaitForExitAsync(deadline.Token);
        }
        catch (OperationCanceledException)
        {
            KillTree(process);
            Assert.Fail("The backup tool did not exit within " + timeout + ".");
        }

        var output = await Task.WhenAll(standardOutput, standardError).WaitAsync(timeout);
        return new BackupToolRun(process.ExitCode, output[0] + System.Environment.NewLine + output[1]);
    }

    public static Dictionary<string, string?> Variables(string? connectionString, string? key, string environment) =>
        new(StringComparer.Ordinal)
        {
            [DotnetEnvironmentVariable] = environment,
            [ConnectionStringVariable] = connectionString,
            [KeyVariable] = key,
        };

    private static string ToolPath()
    {
        var framework = new DirectoryInfo(AppContext.BaseDirectory);
        var configuration = framework.Parent?.Name ?? string.Empty;
        var executable = ProjectName + (OperatingSystem.IsWindows() ? WindowsExtension : string.Empty);

        return Path.Combine(RepositoryRoot(), "src", ProjectName, "bin", configuration, framework.Name, executable);
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, SolutionFileName)))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }

    private static void KillTree(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
        }
    }
}

public sealed record BackupToolRun(int ExitCode, string Output);
