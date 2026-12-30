// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using SharpVault.Domain.Audit;
using SharpVault.Dtos.Audit;

namespace SharpVault.Application.Features.Audit.Common;

public static class AuditCsvWriter
{
    public const string Header =
        "OccurredAtUtc,EventType,ActorId,ActorName,TargetId,TargetName,OwnerId,OwnerName,SecretId,RecipientId,RecipientName,SharePermission,TransferId,ReasonCategory,Reason,IpAddress,UserAgent";

    private const string LineEnd = "\r\n";
    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";
    private const string GuidFormat = "D";
    private const char FieldSeparator = ',';
    private const char Quote = '"';
    private const char GuardPrefix = '\'';
    private const string EscapedQuote = "\"\"";

    private static readonly char[] FormulaTriggers = ['=', '+', '-', '@', '\t', '\r', '\n'];

    public static string Write(IReadOnlyList<AuditEntry> entries, IReadOnlyDictionary<Guid, string> names)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(names);

        var builder = new StringBuilder(Header.Length + LineEnd.Length + entries.Count * 128);
        builder.Append(Header).Append(LineEnd);
        foreach (var entry in entries)
        {
            AppendRow(builder, AuditEntryDtoFactory.ToAdminDto(entry, names));
        }

        return builder.ToString();
    }

    public static string Neutralise(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value ?? string.Empty;
        }

        return StartsWithFormulaTrigger(value) ? GuardPrefix + value : value;
    }

    private static bool StartsWithFormulaTrigger(string value)
    {
        if (FormulaTriggers.Contains(value[0]))
        {
            return true;
        }

        var afterWhitespace = value.TrimStart();
        return afterWhitespace.Length > 0 && FormulaTriggers.Contains(afterWhitespace[0]);
    }

    private static void AppendRow(StringBuilder builder, AuditEntryDto row)
    {
        var fields = new[]
        {
            row.OccurredAt.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture),
            row.EventType.ToString(),
            row.ActorId.ToString(GuidFormat),
            row.ActorName,
            row.TargetId,
            row.TargetName,
            row.OwnerId?.ToString(GuidFormat),
            row.OwnerName,
            row.SecretId?.ToString(GuidFormat),
            row.RecipientId?.ToString(GuidFormat),
            row.RecipientName,
            row.SharePermission,
            row.TransferId?.ToString(GuidFormat),
            row.ReasonCategory,
            row.Reason,
            row.IpAddress,
            row.UserAgent,
        };

        for (var index = 0; index < fields.Length; index++)
        {
            if (index > 0)
            {
                builder.Append(FieldSeparator);
            }

            AppendQuoted(builder, fields[index]);
        }

        builder.Append(LineEnd);
    }

    private static void AppendQuoted(StringBuilder builder, string? value)
    {
        builder.Append(Quote);
        builder.Append(Neutralise(value).Replace(Quote.ToString(), EscapedQuote, StringComparison.Ordinal));
        builder.Append(Quote);
    }
}
