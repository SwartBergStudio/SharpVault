// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using SharpVault.Dtos;

namespace SharpVault.UI.Shared.Services.Clients;

internal static class AuditQueryString
{
    private const string DateFormat = "yyyy-MM-dd";
    private const string GuidFormat = "D";
    private const string Separator = "&";

    public static string Build(DateOnly from, DateOnly to, Guid? userId, string? eventType)
    {
        var parts = new List<string>
        {
            Pair(ApiQuery.From, from.ToString(DateFormat, CultureInfo.InvariantCulture)),
            Pair(ApiQuery.To, to.ToString(DateFormat, CultureInfo.InvariantCulture)),
        };

        if (userId is { } user)
        {
            parts.Add(Pair(ApiQuery.UserId, user.ToString(GuidFormat)));
        }

        if (!string.IsNullOrWhiteSpace(eventType))
        {
            parts.Add(Pair(ApiQuery.EventTypes, eventType));
        }

        return string.Join(Separator, parts);
    }

    public static string WithContinuation(string query, string? continuationToken) =>
        string.IsNullOrWhiteSpace(continuationToken)
            ? query
            : $"{query}{Separator}{Pair(ApiQuery.ContinuationToken, continuationToken)}";

    private static string Pair(string name, string value) => $"{name}={Uri.EscapeDataString(value)}";
}
