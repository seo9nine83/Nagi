using System;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Xml;
using Artemis.Core;
using Xunit;

namespace Artemis.Core.Tests
{
    public class PaletteTests
    {
        private static readonly string PaletteFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Palettes");

        private static string[] PaletteFiles => Directory.GetFiles(PaletteFolder, "*.json");

        [Fact]
        public void EveryBundledPaletteDefinesEveryRole()
        {
            Assert.NotEmpty(PaletteFiles);
            foreach (var file in PaletteFiles)
            {
                var palette = Palette.Parse(Path.GetFileNameWithoutExtension(file), File.ReadAllText(file), null);
                Assert.True(palette.MissingRoles.Count == 0, $"{palette.Id} misses {string.Join(", ", palette.MissingRoles)}");
                Assert.Equal(Palette.Roles.Length, palette.Colors.Count);
            }
        }

        [Fact]
        public void BundlesFiveDarkPalettesWithArtemisFirst()
        {
            var palettes = Palette.LoadFolder(PaletteFolder);

            Assert.Equal("Ink Navy", palettes[0].Name);
            Assert.Equal(new[] { "Last Horizon", "Matte Black", "Night Steel", "Vantablack" },
                palettes.Skip(1).Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal));
            Assert.DoesNotContain(palettes, p => p.IsLight);
        }

        [Fact]
        public void ArtemisPaletteMatchesTheThemeDefaults()
        {
            var artemis = Palette.LoadFolder(PaletteFolder).First();
            var constants = new XmlDocument();
            constants.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Constants.xaml"));
            var names = new XmlNamespaceManager(constants.NameTable);
            names.AddNamespace("p", "http://schemas.microsoft.com/winfx/2006/xaml/presentation");
            names.AddNamespace("x", "http://schemas.microsoft.com/winfx/2006/xaml");

            foreach (var role in Palette.Roles)
            {
                var node = constants.SelectSingleNode($"//p:Color[@x:Key='{Palette.ResourceKey(role)}']", names);
                Assert.True(node != null, $"Constants.xaml has no {Palette.ResourceKey(role)}");
                Assert.Equal((Color)ColorConverter.ConvertFromString(node.InnerText.Trim()), artemis.Colors[role]);
            }
        }

        [Fact]
        public void MissingOrInvalidRoleFallsBackToArtemis()
        {
            var artemis = Palette.Parse("artemis", File.ReadAllText(Path.Combine(PaletteFolder, "artemis.json")), null);

            var partial = Palette.Parse("partial", "{ \"Name\": \"Partial\", \"Colors\": { \"Background\": \"#FF000000\", \"Accent\": \"red\" } }", artemis);

            Assert.Equal(Color.FromArgb(0xFF, 0, 0, 0), partial.Colors["Background"]);
            Assert.Equal(artemis.Colors["Accent"], partial.Colors["Accent"]);
            Assert.Equal(artemis.Colors["Ink"], partial.Colors["Ink"]);
            Assert.Contains("Accent", partial.MissingRoles);
            Assert.DoesNotContain("Background", partial.MissingRoles);
            Assert.False(partial.IsLight);
        }

        [Fact]
        public void NameFallsBackToTheFileName()
        {
            var palette = Palette.Parse("mine", "{ \"Light\": true }", null);

            Assert.Equal("mine", palette.Name);
            Assert.True(palette.IsLight);
            Assert.Empty(palette.Colors);
        }
    }
}
