// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Core;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;

namespace SharpVault.IntegrationTests.DataBackup.Support;

public sealed record BackupRequest(string Method, string Table, string? Filter, string? Select, bool IsQuery)
{
    private const string FilterParameter = "$filter";
    private const string SelectParameter = "$select";
    private const string QueryMarker = "()";
    private const char SegmentSeparator = '/';
    private const char EntityStart = '(';
    private const string RowKeyColumn = "RowKey";

    public bool IsRowKeyCheckFor(string table, string partitionKey) =>
        Table == table && Select == RowKeyColumn && Filter == "PartitionKey eq '" + partitionKey + "'";

    public static BackupRequest From(HttpMessage message)
    {
        var uri = message.Request.Uri.ToUri();
        var path = uri.AbsolutePath.TrimEnd(SegmentSeparator);
        var segment = path[(path.LastIndexOf(SegmentSeparator) + 1)..];
        var method = message.Request.Method.Method;
        var query = QueryHelpers.ParseQuery(uri.Query);

        return new BackupRequest(
            method,
            segment.Split(EntityStart)[0],
            ValueOf(query, FilterParameter),
            ValueOf(query, SelectParameter),
            method == "GET" && segment.EndsWith(QueryMarker, StringComparison.Ordinal));
    }

    private static string? ValueOf(Dictionary<string, StringValues> query, string name) =>
        query.TryGetValue(name, out var values) ? values.ToString() : null;
}
