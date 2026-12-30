// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json.Nodes;
using Azure.Data.Tables;
using SharpVault.Backup.Errors;

namespace SharpVault.Backup.Format;

public static class RowCodec
{
    private const string PartitionKeyProperty = "PartitionKey";
    private const string RowKeyProperty = "RowKey";
    private const string TimestampProperty = "Timestamp";
    private const string PropertiesProperty = "Properties";
    private const string TypeProperty = "Type";
    private const string ValueProperty = "Value";
    private const string SystemPropertyPrefix = "odata.";
    private const string GuidFormat = "D";
    private const string DateTimeFormat = "O";

    private const string StringType = "String";
    private const string BinaryType = "Binary";
    private const string BooleanType = "Boolean";
    private const string DateTimeType = "DateTime";
    private const string GuidType = "Guid";
    private const string Int32Type = "Int32";
    private const string Int64Type = "Int64";

    public static JsonObject Encode(TableEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);

        var properties = new JsonObject();
        foreach (var (name, value) in entity)
        {
            if (value is not null && IsCopied(name))
            {
                properties[name] = EncodeProperty(value);
            }
        }

        return new JsonObject
        {
            [PartitionKeyProperty] = entity.PartitionKey,
            [RowKeyProperty] = entity.RowKey,
            [PropertiesProperty] = properties,
        };
    }

    public static TableEntity Decode(JsonObject row)
    {
        ArgumentNullException.ThrowIfNull(row);

        var entity = new TableEntity(ReadString(row[PartitionKeyProperty]), ReadString(row[RowKeyProperty]));
        var properties = row[PropertiesProperty] as JsonObject ?? throw Malformed();
        foreach (var (name, node) in properties)
        {
            if (!IsCopied(name))
            {
                throw Malformed();
            }

            entity[name] = DecodeProperty(node);
        }

        return entity;
    }

    private static bool IsCopied(string name) =>
        name is not (PartitionKeyProperty or RowKeyProperty or TimestampProperty)
        && !name.StartsWith(SystemPropertyPrefix, StringComparison.Ordinal);

    private static JsonObject EncodeProperty(object value) => value switch
    {
        string text => Typed(StringType, JsonValue.Create(text)),
        bool flag => Typed(BooleanType, JsonValue.Create(flag)),
        int number => Typed(Int32Type, JsonValue.Create(number)),
        long number => Typed(Int64Type, JsonValue.Create(number.ToString(CultureInfo.InvariantCulture))),
        Guid id => Typed(GuidType, JsonValue.Create(id.ToString(GuidFormat, CultureInfo.InvariantCulture))),
        DateTimeOffset moment => Typed(DateTimeType, JsonValue.Create(FormatUtc(moment.UtcDateTime))),
        DateTime moment => Typed(DateTimeType, JsonValue.Create(FormatUtc(ToUtc(moment)))),
        byte[] bytes => Typed(BinaryType, JsonValue.Create(Convert.ToBase64String(bytes))),
        BinaryData data => Typed(BinaryType, JsonValue.Create(Convert.ToBase64String(data.ToArray()))),
        _ => throw new BackupFailedException(BackupMessages.UnsupportedRowType),
    };

    private static JsonObject Typed(string type, JsonNode? value) => new()
    {
        [TypeProperty] = type,
        [ValueProperty] = value,
    };

    private static object DecodeProperty(JsonNode? node)
    {
        if (node is not JsonObject property)
        {
            throw Malformed();
        }

        var value = property[ValueProperty];
        return ReadString(property[TypeProperty]) switch
        {
            StringType => ReadString(value),
            BooleanType => ReadBoolean(value),
            Int32Type => ReadInt32(value),
            Int64Type => ReadInt64(value),
            GuidType => ReadGuid(value),
            DateTimeType => ReadDateTime(value),
            BinaryType => ReadBinary(value),
            _ => throw Malformed(),
        };
    }

    private static string FormatUtc(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString(DateTimeFormat, CultureInfo.InvariantCulture);

    private static DateTime ToUtc(DateTime moment) => moment.Kind switch
    {
        DateTimeKind.Local => moment.ToUniversalTime(),
        DateTimeKind.Unspecified => DateTime.SpecifyKind(moment, DateTimeKind.Utc),
        _ => moment,
    };

    private static string ReadString(JsonNode? node)
    {
        if (node is JsonValue value && value.TryGetValue(out string? text) && text is not null)
        {
            return text;
        }

        throw Malformed();
    }

    private static bool ReadBoolean(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue(out bool flag) ? flag : throw Malformed();

    private static int ReadInt32(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue(out int number) ? number : throw Malformed();

    private static long ReadInt64(JsonNode? node) =>
        long.TryParse(ReadString(node), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : throw Malformed();

    private static Guid ReadGuid(JsonNode? node) =>
        Guid.TryParseExact(ReadString(node), GuidFormat, out var id) ? id : throw Malformed();

    private static DateTimeOffset ReadDateTime(JsonNode? node)
    {
        var text = ReadString(node);
        if (!DateTime.TryParseExact(text, DateTimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var moment))
        {
            throw Malformed();
        }

        return new DateTimeOffset(moment, TimeSpan.Zero);
    }

    private static byte[] ReadBinary(JsonNode? node)
    {
        try
        {
            return Convert.FromBase64String(ReadString(node));
        }
        catch (FormatException)
        {
            throw Malformed();
        }
    }

    private static BackupIntegrityException Malformed() => new();
}
