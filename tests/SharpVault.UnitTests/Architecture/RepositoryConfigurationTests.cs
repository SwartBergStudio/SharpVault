// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.UnitTests.Support;

namespace SharpVault.UnitTests.Architecture;

[Trait("Category", "Security")]
public sealed class RepositoryConfigurationTests
{
    private static readonly string[] ForbiddenFragments =
    [
        "AccountKey",
        "SharedAccessSignature",
        "UseDevelopmentStorage",
        "ConnectionStrings",
        "sig=",
        "DefaultEndpointsProtocol",
        "devstoreaccount1",
        "Password",
        "ClientSecret",
        "KeyMaterial",
    ];

    public static TheoryData<string> ConfigurationFiles
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var file in Directory.EnumerateFiles(Path.Combine(RepositoryRoot.Path, "src"), "*.json", SearchOption.AllDirectories)
                .Where(path => !path.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                    && !path.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                .Where(path => Path.GetFileName(path).StartsWith("appsettings", StringComparison.OrdinalIgnoreCase)
                    || Path.GetFileName(path).Equals("launchSettings.json", StringComparison.OrdinalIgnoreCase)))
            {
                data.Add(Path.GetRelativePath(RepositoryRoot.Path, file));
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ConfigurationFiles))]
    public void ConfigurationFile_Content_ContainsNoConnectionStringsOrSecrets(string relativePath)
    {
        var content = File.ReadAllText(Path.Combine(RepositoryRoot.Path, relativePath));

        foreach (var fragment in ForbiddenFragments)
        {
            Assert.DoesNotContain(fragment, content, StringComparison.OrdinalIgnoreCase);
        }
    }
}
