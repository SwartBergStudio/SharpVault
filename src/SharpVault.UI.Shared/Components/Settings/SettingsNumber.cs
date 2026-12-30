// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;

namespace SharpVault.UI.Shared.Components.Settings;

public sealed record SettingsNumber(string Label, int Minimum, int Maximum)
{
    public string HelpText => $"A whole number from {Text(Minimum)} to {Text(Maximum)}.";

    public string ErrorText => $"Enter a whole number from {Text(Minimum)} to {Text(Maximum)}.";

    public bool TryParse(string? text, out int value)
    {
        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= Minimum && value <= Maximum)
        {
            return true;
        }

        value = 0;
        return false;
    }

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
}
