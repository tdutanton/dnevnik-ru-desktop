using System.Net;
using System.Text.RegularExpressions;

namespace DnevnikDesktop.Core;

/// <summary>Приводит HTML-описания заданий к безопасному простому тексту для WPF.</summary>
public static partial class TextSanitizer
{
    public static string ToPlainText(string? value, int maxLength = 4000)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var text = value;
        text = BreakTagRegex().Replace(text, "\n");
        text = TagRegex().Replace(text, " ");
        text = WebUtility.HtmlDecode(text);
        text = WhitespaceRegex().Replace(text, " ").Trim();

        if (text.Length > maxLength)
        {
            if (maxLength <= 1)
                return text[..Math.Max(0, maxLength)];
            text = text[..(maxLength - 1)].TrimEnd() + "…";
        }

        return text;
    }

    [GeneratedRegex(@"<\s*(br|/p|/div|/li)\s*/?\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex BreakTagRegex();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
