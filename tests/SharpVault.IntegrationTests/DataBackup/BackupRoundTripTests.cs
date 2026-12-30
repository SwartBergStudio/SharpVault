// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Data.Tables;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.DataBackup.Factories;
using SharpVault.IntegrationTests.DataBackup.Support;

namespace SharpVault.IntegrationTests.DataBackup;

[Trait("Category", "Security")]
[Collection(nameof(BackupStorageGroup))]
public sealed class BackupRoundTripTests(BackupStorageFixture fixture) : BackupStorageTest(fixture)
{
    private const string Partition = "round-trip";
    private const string RowKey = "every-type";
    private const string TimestampColumn = "Timestamp";
    private const string ODataPrefix = "odata.";

    [Fact]
    public async Task RoundTrip_EveryColumnType_IsExact()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await Storage.AddAsync(TableNames.Settings, new TableEntity(Partition, RowKey)
        {
            ["EmptyText"] = string.Empty,
            ["Text"] = "Caf\u00e9 \u2713 with commas, quotes \" and \\ slashes",
            ["EmptyBytes"] = Array.Empty<byte>(),
            ["Bytes"] = new byte[] { 0, 127, 128, 255 },
            ["Smallest"] = int.MinValue,
            ["Largest"] = int.MaxValue,
            ["AboveTwoToFiftyThree"] = (1L << 53) + 1,
            ["Flag"] = true,
            ["Moment"] = new DateTimeOffset(2025, 3, 4, 5, 6, 7, TimeSpan.Zero).AddTicks(1234567),
            ["Id"] = Guid.Parse("6f9619ff-8b86-d011-b42d-00c04fc964ff"),
        }, cancellationToken);
        var stored = Properties(await Storage.GetAsync(TableNames.Settings, Partition, RowKey, cancellationToken));

        using var harness = new BackupHarness(Storage);
        var folder = await harness.RunBackupAsync(cancellationToken);
        using var backup = harness.Verify(folder);
        var copied = Properties(BackupHarness.ReadTable(backup, TableNames.Settings).Single());

        Assert.Equal(stored.Keys.Order(StringComparer.Ordinal), copied.Keys.Order(StringComparer.Ordinal));
        foreach (var (name, value) in stored)
        {
            Assert.Equal(value, copied[name]);
        }
    }

    private static Dictionary<string, object> Properties(TableEntity entity) =>
        entity.Where(property => property.Key != TimestampColumn && !property.Key.StartsWith(ODataPrefix, StringComparison.Ordinal))
            .ToDictionary(property => property.Key, property => property.Value, StringComparer.Ordinal);
}
