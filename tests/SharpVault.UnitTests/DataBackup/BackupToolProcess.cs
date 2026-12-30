// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Diagnostics;
using SharpVault.UnitTests.Support;

namespace SharpVault.UnitTests.DataBackup;

public static class BackupToolProcess
{
    public const string ConnectionStringVariable = "ConnectionStrings__tables";
    public const string KeyVariable = "Backup__Key";
    public const string DotnetEnvironmentVariable = "DOTNET_ENVIRONMENT";
    public const string DevelopmentEnvironment = "Development";
    public const string ProductionEnvironment = "Production";
    public const string OutputOption = "--out";
    public const string BackupVerb = "backup";

    private const string ProjectName = "SharpVault.Backup";
    private const string ExecutableName = "SharpVault.Backup";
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
        var executable = ExecutableName + (OperatingSystem.IsWindows() ? WindowsExtension : string.Empty);

        return Path.Combine(RepositoryRoot.Path, "src", ProjectName, "bin", configuration, framework.Name, executable);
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
