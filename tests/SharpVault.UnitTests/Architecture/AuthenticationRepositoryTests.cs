// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Text.Json;
using SharpVault.UnitTests.Support;

namespace SharpVault.UnitTests.Architecture;

[Trait("Category", "Security")]
public sealed class AuthenticationRepositoryTests
{
    [Fact]
    public void Appsettings_AnyFile_CommitsNoAzureAdTenantClientIdOrSecret()
    {
        var files = Directory.EnumerateFiles(Path.Combine(RepositoryRoot.Path, "src"), "appsettings*.json", SearchOption.AllDirectories)
            .Where(path => !IsBuildOutput(path))
            .ToList();

        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (!document.RootElement.TryGetProperty("AzureAd", out var azureAd))
            {
                continue;
            }

            foreach (var forbidden in new[] { "TenantId", "ClientId", "ClientSecret", "ClientCredentials", "Domain" })
            {
                Assert.False(azureAd.TryGetProperty(forbidden, out _), $"{Relative(file)} commits AzureAd:{forbidden}.");
            }
        }
    }

    private static string Relative(string file) => Path.GetRelativePath(RepositoryRoot.Path, file).Replace('\\', '/');

    private static bool IsBuildOutput(string path)
    {
        var separator = Path.DirectorySeparatorChar;
        return path.Contains(separator + "obj" + separator, StringComparison.Ordinal)
            || path.Contains(separator + "bin" + separator, StringComparison.Ordinal);
    }
}
