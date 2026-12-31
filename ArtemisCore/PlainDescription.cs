using System.Net;
using System.Text.RegularExpressions;

namespace Artemis.Core
{
    // A game's HTML description as plain paragraphs, so the About tab can draw it with the theme's own font.
    internal static class PlainDescription
    {
        private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        public static string From(string html)
        {
            if (string.IsNullOrWhiteSpace(html)) return "";
            // Raw line breaks in HTML are only spaces, as Playnite's own description view treats them.
            var text = Regex.Replace(html, @"<\s*(script|style)\b[^>]*>.*?<\s*/\s*\1\s*>", " ", Loose | RegexOptions.Singleline);
            text = Regex.Replace(text, @"\s+", " ");
            text = Regex.Replace(text, @"<\s*br\s*/?\s*>", "\n", Loose);
            text = Regex.Replace(text, @"<\s*li\b[^>]*>", "\n\u2022 ", Loose);
            text = Regex.Replace(text, @"<\s*/\s*(p|div|h[1-6]|ul|ol|li|tr|table|blockquote)\s*>", "\n", Loose);
            text = Regex.Replace(text, @"<[^>]*>", "");
            text = WebUtility.HtmlDecode(text).Replace('\u00a0', ' ');
            text = Regex.Replace(text, @"[ \t]+", " ");
            text = Regex.Replace(text, @" ?\n ?", "\n");
            text = Regex.Replace(text, @"\n{3,}", "\n\n");
            return text.Trim();
        }
    }
}
