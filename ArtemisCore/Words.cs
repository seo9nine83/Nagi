using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace Artemis.Core
{
    public static class Words
    {
        private static readonly CultureInfo EnglishCulture = CultureInfo.GetCultureInfo("en-US");
        private static readonly CultureInfo SpanishCulture = CultureInfo.GetCultureInfo("es-MX");
        private static readonly Lazy<IReadOnlyDictionary<string, string>> EnglishCatalog =
            new Lazy<IReadOnlyDictionary<string, string>>(() => ReadCatalog("en_US"));
        private static readonly Lazy<IReadOnlyDictionary<string, string>> SpanishCatalog =
            new Lazy<IReadOnlyDictionary<string, string>>(() => ReadCatalog("es_ES"));
        private static Func<string, string> lookup;

        public static string Language { get; private set; } = "en";
        public static CultureInfo Culture => Language == "es" ? SpanishCulture : EnglishCulture;

        public static string LanguageFor(string playniteLanguage) =>
            playniteLanguage?.StartsWith("es_", StringComparison.OrdinalIgnoreCase) == true ? "es" : "en";

        internal static void Use(string language, Func<string, string> resourceLookup = null)
        {
            Language = language == "es" ? "es" : "en";
            lookup = resourceLookup ?? (Language == "es" ? (Func<string, string>)(key =>
                SpanishCatalog.Value.TryGetValue(key, out var value) ? value : null) : null);
        }

        internal static string English(string key) =>
            IsKey(key) && EnglishCatalog.Value.TryGetValue(key, out var value) ? value : key;

        public static string Say(string key)
        {
            if (!IsKey(key)) return key;
            var value = lookup?.Invoke(key);
            return string.IsNullOrWhiteSpace(value) || value == key ? English(key) : value;
        }

        public static string Say(string key, params object[] args) => string.Format(Culture, Say(key), args);

        public static string Count(long count, string one, string many)
        {
            var singular = count == 1 || count == -1;
            return Say(singular ? one : many, count.ToString("N0", Culture));
        }

        public static string Number(double value, string format) => value.ToString(format, Culture);

        // A phrase that starts its own line: "yesterday" becomes "Yesterday" ("ayer" becomes "Ayer").
        public static string Capitalized(string text) =>
            string.IsNullOrEmpty(text) ? text : char.ToUpper(text[0], Culture) + text.Substring(1);

        internal static IEnumerable<string> InEveryLanguage(string key)
        {
            yield return English(key);
            if (SpanishCatalog.Value.TryGetValue(key, out var value)) yield return value;
        }

        private static bool IsKey(string value) => value?.StartsWith("ArtemisCoreText", StringComparison.Ordinal) == true;

        private static IReadOnlyDictionary<string, string> ReadCatalog(string locale)
        {
            var directory = Path.GetDirectoryName(new Uri(typeof(Words).Assembly.CodeBase).LocalPath);
            var file = Path.Combine(directory, "Localization", locale + ".xaml");
            XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
            try
            {
                return XDocument.Load(file, LoadOptions.PreserveWhitespace).Root.Elements()
                    .ToDictionary(entry => (string)entry.Attribute(xaml + "Key"), entry => entry.Value, StringComparer.Ordinal);
            }
            catch (Exception error)
            {
                ArtemisLog.Error("Could not read Artemis Core localization " + locale, error);
                return new Dictionary<string, string>();
            }
        }
    }
}
