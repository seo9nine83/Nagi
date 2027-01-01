using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Xml.Linq;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Artemis.Core.Tests
{
    [Collection("Words")]
    public class TranslationTests : IDisposable
    {
        private static readonly Regex FormatIndex = new Regex(@"(?<!\{)(?:\{\{)*\{(\d+)(?:,[^}:]+)?(?::[^}]+)?\}");

        public void Dispose() => Words.Use("en");

        [Theory]
        [InlineData("ArtemisCore", "ArtemisCoreText", "*.cs")]
        [InlineData("theme", "ArtemisSay", "*.xaml")]
        public void CatalogsCoverEveryReferencedKey(string area, string prefix, string filePattern)
        {
            var root = Path.Combine(RepoFolder(), area);
            var english = Catalog(root, "en_US", prefix);
            var spanish = Catalog(root, "es_ES", prefix);
            AssertSameKeys(english.Keys, spanish.Keys);

            var pattern = new Regex(area == "theme" ? @"\{(?:Dynamic|Static)Resource\s+(" + prefix + @"\w+)\s*\}"
                : (char)34 + "(" + prefix + @"\w+)" + (char)34);
            var references = Directory.EnumerateFiles(root, filePattern, SearchOption.AllDirectories)
                .Where(file => !file.Substring(root.Length + 1).Split(Path.DirectorySeparatorChar)
                    .Any(part => part == "bin" || part == "obj" || part == "Localization"))
                .SelectMany(file => pattern.Matches(File.ReadAllText(file)).Cast<Match>().Select(match => match.Groups[1].Value));
            if (area == "ArtemisCore")
                references = references.Concat(Directory.EnumerateFiles(Path.Combine(RepoFolder(), "theme"), "*.xaml", SearchOption.AllDirectories)
                    .SelectMany(file => Regex.Matches(File.ReadAllText(file), @"\{(?:Dynamic|Static)Resource\s+(ArtemisCoreText\w+)\s*\}")
                        .Cast<Match>().Select(match => match.Groups[1].Value)));
            AssertSameKeys(english.Keys, references);

            foreach (var entry in english)
            {
                var source = FormatArguments(entry.Value);
                var localized = FormatArguments(spanish[entry.Key]);
                Assert.True(source.SequenceEqual(localized), "Placeholder indices differ for " + entry.Key);
                Assert.True(CanFormat(entry.Value, source) && CanFormat(spanish[entry.Key], source),
                    "Invalid format for " + entry.Key);
            }
        }

        [Theory]
        [InlineData("es_ES", "es")]
        [InlineData("ES_es", "es")]
        [InlineData("es_MX", "es")]
        [InlineData("fr_FR", "en")]
        [InlineData("english", "en")]
        [InlineData("de_DE", "en")]
        [InlineData(null, "en")]
        public void FormattingFollowsTheLocalePlayniteLoads(string playniteLanguage, string expected) =>
            Assert.Equal(expected, Words.LanguageFor(playniteLanguage));

        [Fact]
        public void SpanishNamesCountsAndNumbers()
        {
            Words.Use("es");
            Assert.Equal("es-MX", Words.Culture.Name);
            Assert.Equal("Apariencia", SettingsCatalog.Build(new Palette[0]).First().Name);
            Assert.Equal("0 juegos", Words.Count(0, "ArtemisCoreText0Game", "ArtemisCoreText0Games"));
            Assert.Equal("1 juego", Words.Count(1, "ArtemisCoreText0Game", "ArtemisCoreText0Games"));
            Assert.Equal("332 juegos", Words.Count(332, "ArtemisCoreText0Game", "ArtemisCoreText0Games"));
        }

        [Fact]
        public void MissingSpanishMessageUsesEnglishWhileOthersUseSpanish()
        {
            var spanish = new Dictionary<string, string> { { "ArtemisCoreTextBack", "Volver" } };
            Words.Use("es", key => spanish.TryGetValue(key, out var value) ? value : key);
            Assert.Equal("Volver", Words.Say("ArtemisCoreTextBack"));
            Assert.Equal("Play", Words.Say("ArtemisCoreTextPlay"));
            Assert.Equal("Hollow Knight", Words.Say("Hollow Knight"));

            Words.Use("en");
            Assert.Equal("Back", Words.Say("ArtemisCoreTextBack"));
            Assert.Equal("0 games", Words.Count(0, "ArtemisCoreText0Game", "ArtemisCoreText0Games"));
        }

        [Theory]
        [InlineData("theme", "ArtemisSayBack")]
        [InlineData("ArtemisCore", "ArtemisCoreTextBack")]
        public void WpfLoadsEnglishAndOverlaysSpanish(string area, string key)
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var folder = Path.Combine(RepoFolder(), area, "Localization");
                    var resources = new ResourceDictionary();
                    using (var english = File.OpenRead(Path.Combine(folder, "en_US.xaml")))
                        resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(english));
                    Assert.Equal("Back", resources[key]);
                    using (var spanish = File.OpenRead(Path.Combine(folder, "es_ES.xaml")))
                        resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(spanish));
                    Assert.Equal("Volver", resources[key]);
                    resources.MergedDictionaries[1].Remove(key);
                    Assert.Equal("Back", resources[key]);
                }
                catch (Exception error) { failure = error; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
        }

        private static Dictionary<string, string> Catalog(string root, string locale, string prefix)
        {
            var file = Path.Combine(root, "Localization", locale + ".xaml");
            var dictionary = XDocument.Load(file, LoadOptions.PreserveWhitespace).Root;
            XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
            XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
            XNamespace system = "clr-namespace:System;assembly=mscorlib";
            Assert.Equal(wpf + "ResourceDictionary", dictionary.Name);
            var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in dictionary.Elements())
            {
                Assert.Equal(system + "String", entry.Name);
                var key = (string)entry.Attribute(xaml + "Key");
                Assert.StartsWith(prefix, key);
                Assert.False(entries.ContainsKey(key), "Duplicate " + key + " in " + file);
                Assert.False(string.IsNullOrWhiteSpace(entry.Value), "Blank " + key + " in " + file);
                entries.Add(key, entry.Value);
            }
            return entries;
        }

        private static void AssertSameKeys(IEnumerable<string> expected, IEnumerable<string> actual)
        {
            var missing = expected.Except(actual).OrderBy(key => key).ToArray();
            var extra = actual.Except(expected).OrderBy(key => key).ToArray();
            Assert.True(missing.Length + extra.Length == 0,
                "Missing or unused: " + string.Join(", ", missing) + "\nUnexpected or undefined: " + string.Join(", ", extra));
        }

        private static int[] FormatArguments(string value) => FormatIndex.Matches(value).Cast<Match>()
            .Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)).Distinct().OrderBy(index => index).ToArray();

        private static bool CanFormat(string value, int[] indexes)
        {
            if (indexes.Length == 0 && value.IndexOfAny(new[] { '{', '}' }) < 0) return true;
            if (indexes.Length == 0 || indexes.Last() > 20) return false;
            try
            {
                string.Format(CultureInfo.InvariantCulture, value, Enumerable.Repeat<object>(1, indexes.Last() + 1).ToArray());
                return true;
            }
            catch (FormatException) { return false; }
        }

        private static string RepoFolder()
        {
            for (var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); dir != null; dir = dir.Parent)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "ArtemisCore")) && Directory.Exists(Path.Combine(dir.FullName, "theme"))) return dir.FullName;
            }
            throw new DirectoryNotFoundException("No repository above the test output.");
        }
    }
}
