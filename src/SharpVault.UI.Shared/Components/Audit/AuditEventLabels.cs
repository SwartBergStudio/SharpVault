// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Text.RegularExpressions;
using SharpVault.Dtos.Audit;
using SharpVault.UI.Shared.Components.Common;

namespace SharpVault.UI.Shared.Components.Audit;

public static partial class AuditEventLabels
{
    public const string AllEventsText = "All events";

    public static IReadOnlyList<SvSelectOption> Options { get; } =
        [new SvSelectOption(string.Empty, AllEventsText), .. Enum.GetNames<AuditEventTypeDto>().Select(name => new SvSelectOption(name, WordsOf(name)))];

    public static string For(AuditEventTypeDto eventType) => WordsOf(eventType.ToString());

    private static string WordsOf(string name) => WordBoundary().Replace(name, " ");

    [GeneratedRegex("(?<=[a-z0-9])(?=[A-Z])", RegexOptions.CultureInvariant)]
    private static partial Regex WordBoundary();
}
