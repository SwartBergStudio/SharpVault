// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Diagnostics;

namespace SharpVault.IntegrationTests.ApiTests.Container;

[Trait("Category", "Container")]
public sealed class ContainerPublishTests
{
    private const string SolutionFileName = "SharpVault.slnx";
    private const string SourceDirectory = "src";
    private const string PublishDirectory = "publish";
    private const string DevelopmentSettingsFileName = "appsettings.Development.json";
    private const string SecretsFileName = "secrets.json";
    private const string EnvironmentFileName = ".env";
    private static readonly string[] ForbiddenFileNames = [DevelopmentSettingsFileName, SecretsFileName, EnvironmentFileName];
    private static readonly string[] ForbiddenExtensions = [".pfx", ".pem", ".key"];
    private static readonly string[] RootBuildFiles = ["Directory.Build.props", "Directory.Packages.props", "global.json", ".editorconfig"];
    private static readonly string[] BuildOutputDirectories = ["bin", "obj"];
    private static readonly TimeSpan PublishTimeout = TimeSpan.FromMinutes(5);

    [Theory]
    [InlineData("src/SharpVault.Api/SharpVault.Api.csproj")]
    [InlineData("src/SharpVault.Web/SharpVault.Web.csproj")]
    public async Task PublishedOutput_HoldsNoDevelopmentSettingsOrKeyFiles(string projectPath)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var workspace = Directory.CreateTempSubdirectory("sharpvault-publish-").FullName;
        try
        {
            var repositoryRoot = LocateRepositoryRoot();
            CopyBuildInputs(repositoryRoot, workspace);
            var publishDirectory = Path.Combine(workspace, PublishDirectory);
            var project = Path.Combine(workspace, projectPath.Replace('/', Path.DirectorySeparatorChar));

            var exitCode = await RunPublishAsync(project, publishDirectory, cancellationToken);

            Assert.Equal(0, exitCode);
            Assert.DoesNotContain(Directory.EnumerateFiles(publishDirectory, "*", SearchOption.AllDirectories), IsForbidden);
        }
        finally
        {
            Directory.Delete(workspace, recursive: true);
        }
    }

    private static void CopyBuildInputs(string repositoryRoot, string workspace)
    {
        foreach (var file in RootBuildFiles)
        {
            File.Copy(Path.Combine(repositoryRoot, file), Path.Combine(workspace, file));
        }

        CopyTree(Path.Combine(repositoryRoot, SourceDirectory), Path.Combine(workspace, SourceDirectory));
    }

    private static void CopyTree(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }

        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            var name = Path.GetFileName(directory);
            if (!BuildOutputDirectories.Contains(name, StringComparer.Ordinal))
            {
                CopyTree(directory, Path.Combine(destination, name));
            }
        }
    }

    private static bool IsForbidden(string path)
    {
        var name = Path.GetFileName(path);
        return ForbiddenFileNames.Contains(name, StringComparer.OrdinalIgnoreCase)
            || ForbiddenExtensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase);
    }

    private static async Task<int> RunPublishAsync(string project, string publishDirectory, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.ArgumentList.Add("publish");
        startInfo.ArgumentList.Add(project);
        startInfo.ArgumentList.Add("-c");
        startInfo.ArgumentList.Add("Release");
        startInfo.ArgumentList.Add("-r");
        startInfo.ArgumentList.Add("linux-x64");
        startInfo.ArgumentList.Add("--self-contained");
        startInfo.ArgumentList.Add("false");
        startInfo.ArgumentList.Add("-o");
        startInfo.ArgumentList.Add(publishDirectory);
        startInfo.ArgumentList.Add("-nodeReuse:false");
        startInfo.ArgumentList.Add("-p:UseSharedCompilation=false");

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("The dotnet publish process did not start.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(PublishTimeout);
        try
        {
            var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            await Task.WhenAll(stdout, stderr);
            return process.ExitCode;
        }
        catch (OperationCanceledException) when (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }
    }

    private static string LocateRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, SolutionFileName)))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("The repository root could not be located.");
    }
}
