// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Data.Tables;
using SharpVault.Backup;
using SharpVault.Backup.Errors;
using SharpVault.Backup.Format;

namespace SharpVault.UnitTests.DataBackup;

[Collection(nameof(BackupUnitGroup))]
public sealed class RowCodecTests
{
    private const string TimestampColumn = "Timestamp";

    [Fact]
    public void RowCodec_EveryType_RoundTripsInMemory()
    {
        var original = new TableEntity("owner", "row")
        {
            ["Text"] = "Hello \u2713",
            ["EmptyText"] = string.Empty,
            ["Flag"] = true,
            ["Small"] = int.MinValue,
            ["Large"] = (1L << 53) + 1,
            ["Id"] = Guid.Parse("6f9619ff-8b86-d011-b42d-00c04fc964ff"),
            ["Moment"] = new DateTimeOffset(2025, 3, 4, 5, 6, 7, TimeSpan.Zero).AddTicks(1234567),
            ["Bytes"] = new byte[] { 0, 1, 254, 255 },
            ["EmptyBytes"] = Array.Empty<byte>(),
            [TimestampColumn] = DateTimeOffset.UtcNow,
        };

        var decoded = RowCodec.Decode(RowCodec.Encode(original));

        Assert.Equal(original.PartitionKey, decoded.PartitionKey);
        Assert.Equal(original.RowKey, decoded.RowKey);
        Assert.False(decoded.ContainsKey(TimestampColumn));
        foreach (var (name, value) in original.Where(property => property.Key != TimestampColumn))
        {
            Assert.Equal(value, decoded[name]);
        }
    }

    [Fact]
    public void RowCodec_DoubleProperty_Refuses()
    {
        var entity = new TableEntity("owner", "row") { ["Ratio"] = 1.5d };

        var exception = Assert.Throws<BackupFailedException>(() => RowCodec.Encode(entity));

        Assert.Equal(BackupMessages.UnsupportedRowType, exception.Message);
    }
}
