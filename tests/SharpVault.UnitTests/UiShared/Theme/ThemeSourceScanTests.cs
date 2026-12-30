// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.UnitTests.Support.Theme;

namespace SharpVault.UnitTests.UiShared.Theme;

public sealed class ThemeSourceScanTests
{
    [Fact]
    [Trait("Category", "Security")]
    public void RazorSources_SecretInputs_DisableSpellcheckAutocorrectAndAutocapitalize()
    {
        var offences = new List<string>();
        foreach (var file in UiSourceFiles.WithExtension(".razor"))
        {
            foreach (var tag in RazorTags.Find(file.Text).Where(IsSecretInput))
            {
                if (!IsComplete(tag))
                {
                    offences.Add($"{file.RelativePath}: {tag.Text}");
                }
            }
        }

        Assert.True(offences.Count == 0, string.Join(Environment.NewLine, offences));
    }

    [Theory]
    [Trait("Category", "Security")]
    [InlineData("<input type=\"password\" id=\"x\" />", false)]
    [InlineData("<input type=\"password\" id=\"x\" spellcheck=\"false\" autocapitalize=\"off\" autocorrect=\"off\" autocomplete=\"new-password\" />", true)]
    public void SecretInputRule_SampleMarkup_IsRecognisedAsCompleteOrIncomplete(string markup, bool expectedComplete)
    {
        var tag = Assert.Single(RazorTags.Find(markup));

        Assert.True(IsSecretInput(tag));
        Assert.Equal(expectedComplete, IsComplete(tag));
    }

    [Fact]
    [Trait("Category", "Security")]
    public void StyleSheets_Print_HidesRevealedValues()
    {
        var css = ThemeStylesheet.Load();
        var start = css.IndexOf("@media print {", StringComparison.Ordinal);
        Assert.True(start >= 0, "app.css has no print rule.");
        var end = css.IndexOf("\n}", start, StringComparison.Ordinal);
        Assert.True(end > start, "The print rule has no end.");
        Assert.Contains(".sv-secret[data-state=\"revealed\"] .sv-secret__value { visibility: hidden; }", css[start..end], StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Security")]
    public void StyleSheets_Disconnected_HidesSensitiveValues()
    {
        Assert.Matches(@"html\[data-sv-disconnected\] \[data-sv-sensitive\] \{\s*visibility: hidden;", ThemeStylesheet.Load());
    }

    private static bool IsSecretInput(RazorTag tag)
    {
        var isInput = tag.Name is "input" or "textarea" || tag.Name.StartsWith("Input", StringComparison.Ordinal);
        if (!isInput)
        {
            return false;
        }

        var type = RazorTags.AttributeValue(tag, "type");
        var cssClass = RazorTags.AttributeValue(tag, "class");
        return string.Equals(type, "password", StringComparison.OrdinalIgnoreCase)
            || (cssClass is not null && cssClass.Contains("sv-input--secret", StringComparison.Ordinal));
    }

    private static bool IsComplete(RazorTag tag) =>
        RazorTags.AttributeValue(tag, "spellcheck") == "false"
        && RazorTags.AttributeValue(tag, "autocapitalize") == "off"
        && RazorTags.AttributeValue(tag, "autocorrect") == "off"
        && RazorTags.HasAttribute(tag, "autocomplete");
}
