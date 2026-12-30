// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.IntegrationTests.Storage;

public static class SettingsReadAssertions
{
    private const string SettingsRowPrefix = "/Settings(";

    public static void AssertOnlySettingsReads(IReadOnlyList<RecordedStorageRequest> requests)
    {
        ArgumentNullException.ThrowIfNull(requests);

        Assert.DoesNotContain(requests, request => !request.Path.Contains(SettingsRowPrefix, StringComparison.Ordinal));
        Assert.InRange(requests.Count, 0, 1);
    }
}
