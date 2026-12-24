using System;
using System.Linq;

namespace Nagi.Core
{
    // Home's title: the name in capitals with its second word in the cover's color, and a subtitle (after ":" or a spaced
    // dash) set above it in that color.
    public sealed class TitleParts
    {
        private const int LongSubtitle = 26;
        private const int KeptSubtitle = 16;
        private static readonly string[] Separators = { ":", " - ", " \u2013 ", " \u2014 " };

        private TitleParts(string subtitle, string first, string second, string rest)
        {
            Subtitle = subtitle;
            First = first;
            Second = second;
            Rest = rest;
        }

        public string Subtitle { get; }
        public string First { get; }
        public string Second { get; }
        public string Rest { get; }

        public static TitleParts Of(string name)
        {
            var title = (name ?? "").Trim().ToUpper(System.Globalization.CultureInfo.CurrentCulture);
            var subtitle = "";
            var found = Separators.Select(s => new { At = title.IndexOf(s, StringComparison.Ordinal), s.Length })
                .Where(s => s.At > 0).OrderBy(s => s.At).FirstOrDefault();
            if (found != null)
            {
                var after = title.Substring(found.At + found.Length).Trim();
                if (after.Length > 0)
                {
                    subtitle = Shorten(after);
                    title = title.Substring(0, found.At).Trim();
                }
            }

            var words = title.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length < 2) return new TitleParts(subtitle, title, "", "");
            var rest = string.Join(" ", words.Skip(2));
            return new TitleParts(subtitle, words[0] + " ", words[1], rest.Length > 0 ? " " + rest : "");
        }

        private static string Shorten(string subtitle)
        {
            if (subtitle.Length <= LongSubtitle) return subtitle;
            var cut = subtitle.LastIndexOf(' ', KeptSubtitle);
            return subtitle.Substring(0, cut > 0 ? cut : KeptSubtitle).TrimEnd() + "...";
        }
    }
}
